using System.Diagnostics;
using Abyss.Native;

namespace Abyss.Core.Scenes;

/// <summary>
/// Loads scenes into a world and unloads them while a game plays, a slice at a time, so no frame pays
/// for a whole scene.
/// </summary>
/// <remarks>
/// <para>
/// A load has three phases. The file (text, or a built game's <see cref="SceneImage"/>) is read and
/// parsed on the thread pool. The scene is built in slices, as much each frame as fits
/// <see cref="Budget"/>, into a loading scene that is not seen (<see cref="World.SetSceneLoading"/>).
/// Then it is shown at once, or held <see cref="SceneState.Ready"/> until <see cref="Activate"/>, or
/// shown a few entities per frame (<see cref="ScenePace.Gradual"/>). An unload hides the scene at once
/// and despawns it in slices, children first; a gradual one only despawns.
/// </para>
/// <para>
/// <see cref="Load(string, SceneMode, bool, ScenePace)"/>, <see cref="Unload"/> and
/// <see cref="Activate"/> may be called from parallel systems, as <see cref="SystemContext.Scenes"/>
/// does: each is queued and the scene's id returned at once. <see cref="Step"/> does the work once a
/// frame, between frames, on the thread that runs them.
/// </para>
/// <para>
/// A path is under the world's assets (<see cref="World.AssetRoot"/>), such as
/// <c>scenes/level.scene</c>, looked up first in packs mounted on the world (<see cref="World.MountPack"/>).
/// A failure (a missing file, one this build cannot read) is logged under <c>scene</c> and the scene
/// is gone; what a file could not say exactly is a warning when it is shown.
/// </para>
/// </remarks>
public sealed class SceneLoader
{
    /// <summary>What a load's news is written to the log as.</summary>
    public const string LogSource = "scene";

    /// <summary>How many entities an unload despawns as one piece.</summary>
    internal const int DespawnedAtOnce = 64;

    /// <summary>How many entities a gradual show shows as one piece.</summary>
    internal const int ShownAtOnce = 64;

    private readonly World _world;
    private readonly Lock _gate = new();

    /// <summary>Asked for, and not yet started: the scene's entity is not made until the next step.</summary>
    private readonly List<Loaded> _asked = [];

    /// <summary>Started, in the order asked: reading, building, or built and held.</summary>
    private readonly List<Loaded> _loads = [];

    /// <summary>Hiding and going, in the order asked.</summary>
    private readonly List<Unloaded> _unloads = [];

    /// <summary>The scenes that were shown at the last step, for <see cref="StateOf"/> to say so.</summary>
    private readonly HashSet<ulong> _shown = [];

    // What a step works through and times itself with, kept from step to step so that a step,
    // which runs every frame whether or not anything is loading, makes no garbage.
    private readonly List<Loaded> _stepAsked = [];
    private readonly List<Loaded> _stepLoads = [];
    private readonly List<Unloaded> _stepUnloads = [];
    private readonly List<ulong> _scenes = [];
    private readonly Stopwatch _watch = new();
    private readonly Func<bool> _enough;

    internal SceneLoader(World world)
    {
        _world = world;

        // Asked after each piece: whether this step has spent its budget.
        _enough = () => _watch.Elapsed >= Budget;
    }

    /// <summary>
    /// How long each frame's step may build and despawn for: four milliseconds unless the game says
    /// otherwise, a quarter of a frame at 60 FPS.
    /// </summary>
    /// <remarks>
    /// Checked after each piece, so a step does at least one and overruns by one piece at most. Zero
    /// builds one piece a frame.
    /// </remarks>
    public TimeSpan Budget { get; set; } = TimeSpan.FromMilliseconds(4);

    /// <summary>What every file under the assets is called, so a scene finds a file that moved; empty to follow paths alone.</summary>
    public AssetDatabase Database { get; set; } = AssetDatabase.Empty;

    /// <summary>Where the prefabs a scene instances are read from.</summary>
    public IPrefabSource Prefabs { get; set; } = PrefabSource.None;

    /// <summary>
    /// Where the imports of the project's models are, which a game's code reads a model's prefab
    /// from (<see cref="World.LoadPrefab(string)"/>), its whole path; empty for the cache beside the
    /// assets, <see cref="ModelImporter.CacheFolder"/>, where the editor keeps it.
    /// </summary>
    public string Cache { get; set; } = string.Empty;

    /// <summary>
    /// Whether a load lets go of what it loaded (meshes, materials, images) once its entities hold it, so
    /// it goes when the scene is unloaded. A game's do; the editor keeps what it loaded, which an undo
    /// may name again, and lets go of what a game played loaded when it stops.
    /// </summary>
    public bool LetsGo { get; set; } = true;

    /// <summary>Whether anything is being loaded or unloaded, or is held ready.</summary>
    public bool IsBusy
    {
        get
        {
            lock (_gate)
            {
                return _asked.Count + _loads.Count + _unloads.Count > 0;
            }
        }
    }

    /// <summary>
    /// Starts loading a scene and returns it at once, before any of it is read.
    /// </summary>
    /// <param name="path">The scene's file, under the world's assets: <c>scenes/level.scene</c>.</param>
    /// <param name="mode">
    /// <see cref="SceneMode.Single"/> to unload every other scene when this one is shown;
    /// <see cref="SceneMode.Additive"/> to keep them.
    /// </param>
    /// <param name="hold">
    /// Whether to hold it once built, <see cref="SceneState.Ready"/>, until <see cref="Activate"/>: for a
    /// loading screen that waits for the player.
    /// </param>
    /// <param name="pace">
    /// Whether it is shown at once, the default, or a few entities per frame over several frames, for a
    /// scene large enough that showing it at once would hitch; see <see cref="ScenePace"/>. A single-mode
    /// load unloads the others at the same pace.
    /// </param>
    /// <returns>The scene, which <see cref="StateOf"/> and <see cref="ProgressOf"/> track.</returns>
    public SceneId Load(
        string path,
        SceneMode mode = SceneMode.Single,
        bool hold = false,
        ScenePace pace = ScenePace.AtOnce)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        SceneId scene = _world.ReserveScene();

        lock (_gate)
        {
            _asked.Add(new Loaded(scene, path, mode, pace) { Hold = hold });
        }

        return scene;
    }

    /// <summary>
    /// Starts loading a scene by its key - <c>Addresses.Scenes.Level</c> - found by its identity
    /// wherever it is, then by its address; see <see cref="Load(string, SceneMode, bool, ScenePace)"/>.
    /// </summary>
    /// <param name="scene">The key the build wrote for an addressable scene.</param>
    /// <param name="mode">Whether the other scenes go once it is shown, or stay.</param>
    /// <param name="hold">Whether to hold it, built, until <see cref="Activate"/>.</param>
    /// <param name="pace">Whether it is shown all at once, or over several frames, a few entities at a time.</param>
    public SceneId Load(
        SceneAddress scene,
        SceneMode mode = SceneMode.Single,
        bool hold = false,
        ScenePace pace = ScenePace.AtOnce) =>
        Load(_world.PathOf(scene), mode, hold, pace);

    /// <summary>
    /// Starts loading the scene a component names, found by its identity wherever it is; see
    /// <see cref="Load(string, SceneMode, bool, ScenePace)"/>.
    /// </summary>
    /// <param name="scene">What the component holds: a scene's identity.</param>
    /// <param name="mode">Whether the other scenes go once it is shown, or stay.</param>
    /// <param name="hold">Whether to hold it, built, until <see cref="Activate"/>.</param>
    /// <param name="pace">Whether it is shown all at once, or over several frames, a few entities at a time.</param>
    /// <exception cref="ArgumentException">It names no scene.</exception>
    public SceneId Load(
        SceneRef scene,
        SceneMode mode = SceneMode.Single,
        bool hold = false,
        ScenePace pace = ScenePace.AtOnce)
    {
        if (scene.IsNone)
        {
            throw new ArgumentException("the reference names no scene: nothing was put in its slot", nameof(scene));
        }

        return Load(SceneAddress.FromId(scene.Id), mode, hold, pace);
    }

    /// <summary>Lets a scene held ready be shown, at the next step; one not held is shown when it is built anyway.</summary>
    public void Activate(SceneId scene)
    {
        lock (_gate)
        {
            if (Find(scene) is { } load)
            {
                load.Hold = false;
            }
        }
    }

    /// <summary>
    /// Starts unloading a scene: at the next step everything in it is hidden at once, and then
    /// despawned a slice at a time, everything under an entity before it, the scene last. A scene
    /// still loading stops loading.
    /// </summary>
    /// <param name="scene">The scene to unload.</param>
    /// <param name="pace">
    /// <see cref="ScenePace.Gradual"/> to hide nothing and only despawn it, within the budget, so
    /// that no frame pays even for hiding it; what is not despawned yet is still seen. A scene asked
    /// to go twice goes at the pace it was first asked to.
    /// </param>
    public void Unload(SceneId scene, ScenePace pace = ScenePace.AtOnce)
    {
        lock (_gate)
        {
            if (Find(_asked, scene) is { } asked)
            {
                // Its entity was never made; the id it had reserved goes unused.
                _asked.Remove(asked);
                return;
            }

            if (Find(_loads, scene) is { } started)
            {
                started.Dropped = true;
            }

            if (!Unloading(scene))
            {
                _unloads.Add(new Unloaded(scene, pace));
            }
        }
    }

    /// <summary>Where a scene is: loading, held ready, shown, unloading - or none, for one gone or never there.</summary>
    /// <remarks>
    /// A scene made some other way - opened in the editor, applied with <see cref="SceneFile"/> - is
    /// <see cref="SceneState.Active"/> from the first step after it is made.
    /// </remarks>
    public SceneState StateOf(SceneId scene)
    {
        lock (_gate)
        {
            if (Unloading(scene))
            {
                return SceneState.Unloading;
            }

            if (Find(scene) is { } load)
            {
                return load.Built && load.Hold ? SceneState.Ready : SceneState.Loading;
            }

            return _shown.Contains(scene.Value) ? SceneState.Active : SceneState.None;
        }
    }

    /// <summary>How far a scene's load has got, from nothing to all of it: one for a scene shown or held ready.</summary>
    /// <remarks>
    /// A scene shown gradually counts the pieces it is shown in among its pieces, so it is all of it
    /// once all of it is shown, and a little short of that while it is held ready.
    /// </remarks>
    public float ProgressOf(SceneId scene)
    {
        lock (_gate)
        {
            if (Find(scene) is { } load)
            {
                return load.Built && load.Pace == ScenePace.AtOnce ? 1f : load.Progress;
            }

            return _shown.Contains(scene.Value) ? 1f : 0f;
        }
    }

    /// <summary>
    /// Does this frame's loading and unloading, within <see cref="Budget"/>: on the thread that runs
    /// the frame, between the frames systems run in, once a frame.
    /// </summary>
    public void Step()
    {
        // The engine's work for the game, a part of its own in the game's frame.
        using HostRun part = HostProfile.Part("Scenes");
        _watch.Restart();
        Func<bool> enough = _enough;

        // Worked through from lists kept for it, filled under the gate and emptied as the step ends: a
        // Load or Unload asked meanwhile, from a parallel system, goes to the gate's lists for the next.
        lock (_gate)
        {
            _stepAsked.AddRange(_asked);
            _asked.Clear();
            _loads.AddRange(_stepAsked);
            _stepLoads.AddRange(_loads);
            _stepUnloads.AddRange(_unloads);
        }

        try
        {
            foreach (Loaded load in _stepAsked)
            {
                Begin(load);
            }

            // Whether this step has done any work yet: the budget is asked after a piece, never before
            // the first, so a step always moves on - at a budget of zero, by one piece.
            bool worked = false;
            bool Spent() => worked && enough();

            // Unloads first: what is going at once is hidden at once, whatever is still to be built; what
            // goes gradually waits for the budget, as building does.
            foreach (Unloaded unload in _stepUnloads)
            {
                if (!Spent() || (unload.Entities is null && unload.Pace == ScenePace.AtOnce))
                {
                    Continue(unload, enough);
                    worked = true;
                }
            }

            foreach (Loaded load in _stepLoads)
            {
                if (load.Dropped)
                {
                    Forget(load);
                    continue;
                }

                if (!load.Built && !Spent())
                {
                    worked |= Build(load, enough);
                }

                bool hold;
                lock (_gate)
                {
                    hold = load.Hold;
                }

                if (!load.Built || hold)
                {
                    continue;
                }

                if (load.Pace == ScenePace.AtOnce)
                {
                    Show(load);
                }
                else if (!Spent())
                {
                    worked |= ShowSome(load, enough);
                }
            }

            // What a single scene shown just now unloads is hidden in the same step, so the frame that
            // shows the one shows none of the others; what goes gradually goes from the next.
            _stepUnloads.Clear();
            lock (_gate)
            {
                foreach (Unloaded unload in _unloads)
                {
                    if (unload.Entities is null && unload.Pace == ScenePace.AtOnce)
                    {
                        _stepUnloads.Add(unload);
                    }
                }
            }

            foreach (Unloaded unload in _stepUnloads)
            {
                Continue(unload, static () => true);
            }
        }
        finally
        {
            _stepAsked.Clear();
            _stepLoads.Clear();
            _stepUnloads.Clear();
        }

        Look();

        // And the prefabs a game loaded: what arrived taken in, and the instances waiting for it built.
        _world.PrefabsIfAny?.Step();
    }

    /// <summary>
    /// Drops every load and unload, as they are: what Stop does, before it puts the world back as it
    /// was when Play was pressed - which takes away whatever they had made.
    /// </summary>
    public void Forget()
    {
        lock (_gate)
        {
            _asked.Clear();
            _loads.Clear();
            _unloads.Clear();
            _shown.Clear();
        }

        // And the prefabs the game loaded, with the instances waiting for them: what they held is
        // given back by putting the world back.
        _world.PrefabsIfAny?.Forget();
    }

    /// <summary>A load asked for or started, by its scene.</summary>
    // Loops rather than List.Find and Exists: a lambda that captures the scene would be made at every call,
    // and every step asks it of each scene, as StateOf and ProgressOf do of theirs every frame.
    private Loaded? Find(SceneId scene) => Find(_loads, scene) ?? Find(_asked, scene);

    private static Loaded? Find(List<Loaded> loads, SceneId scene)
    {
        foreach (Loaded load in loads)
        {
            if (load.Scene == scene)
            {
                return load;
            }
        }

        return null;
    }

    private bool Unloading(SceneId scene)
    {
        foreach (Unloaded unload in _unloads)
        {
            if (unload.Scene == scene)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Makes the scene's entity, loading, and starts reading its file off the frame.</summary>
    private void Begin(Loaded load)
    {
        try
        {
            _world.CreateSceneAt(load.Scene, SceneFile.NameOf(load.Path), load.Path, loading: true);
        }
        catch (AbyssException refused)
        {
            Failed(load, $"its scene could not be made: {refused.Message}");
            return;
        }

        // A built game's scene is in its pack, as its image, read off the frame from the pack's own
        // copy, which any thread may read; in a browser, now (see Browser).
        if (_world.Packed(load.Path) is ({ } pack, PackEntryKind.Scene or PackEntryKind.Prefab))
        {
            load.Reading = Browser.OffFrame<object>(() => SceneImage.Read(pack.Read(load.Path)!));
            return;
        }

        string? file = Whole(load.Path);
        if (file is null)
        {
            Failed(load, "it is not under the assets");
            return;
        }

        // As the editor plays the game, a scene of an add-on not attached is not found, as in a built game.
        if (_world.HiddenIn(load.Path) is { } addOn)
        {
            Failed(load, $"it is in the add-on {addOn.Name}, {addOn.File}, which is not attached");
            return;
        }

        // A scene's text or its image, told apart by how it starts: a built game's scenes are
        // images, and a scene file is read as one wherever it is.
        load.Reading = Browser.OffFrame<object>(() =>
        {
            byte[] bytes = File.ReadAllBytes(file);
            return SceneImage.Is(bytes)
                ? SceneImage.Read(bytes)
                : SceneJson.Read(new MemoryStream(bytes, writable: false));
        });
    }

    /// <summary>A path under the world's assets as a whole one, or null for one that leads out of them.</summary>
    private string? Whole(string path)
    {
        string root = _world.AssetRoot ?? Environment.CurrentDirectory;
        string whole = Path.GetFullPath(Path.Combine(root, path));
        string under = Path.GetRelativePath(root, whole);

        return under.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(under) ? null : whole;
    }

    /// <summary>Builds as much of a load as the budget leaves, once its file has been read.</summary>
    /// <returns>Whether it did any: not while its file is still being read.</returns>
    private bool Build(Loaded load, Func<bool> enough)
    {
        if (load.Reading is not { IsCompleted: true } reading)
        {
            return false;
        }

        // Somebody else may have taken the scene away - an unload by another way, Stop putting the
        // world back - and what is built after that would be in no scene, and seen.
        try
        {
            _world.IsSceneLoading(load.Scene);
        }
        catch (AbyssException)
        {
            Forget(load);
            return false;
        }

        try
        {
            load.Building ??= reading.Result switch
            {
                SceneImage image => new SceneFile.ImageBuilding(_world, image, load.Scene, Database) { LetsGo = LetsGo },
                _ => new SceneFile.Building(_world, (SceneDocument)reading.Result, load.Scene, Database, Prefabs) { LetsGo = LetsGo },
            };

            bool done = load.Building.Step(enough);

            lock (_gate)
            {
                load.Progress = load.Pace == ScenePace.AtOnce ? load.Building.Progress : Shown(load);
                load.Built = done;
            }
        }
        catch (Exception error) when (error is AggregateException or IOException or UnauthorizedAccessException or SceneFormatException or System.Text.Json.JsonException or AbyssException)
        {
            string why = error is AggregateException { InnerException: { } inner } ? inner.Message : error.Message;
            Failed(load, why);
        }

        return true;
    }

    /// <summary>
    /// Shows as many of a built scene's entities as the budget leaves, <see cref="ShownAtOnce"/> a
    /// piece, and the scene once every one is shown: what <see cref="ScenePace.Gradual"/> does.
    /// </summary>
    /// <remarks>
    /// The first piece puts the scene's list in tree order, so it comes in as its file has it, a thing
    /// then what is under it, not a kind of entity at a time. The engine shows whatever above an entity
    /// is still loading with it, so nothing shows under something hidden.
    /// </remarks>
    /// <returns>Whether it did any.</returns>
    private bool ShowSome(Loaded load, Func<bool> enough)
    {
        if (load.Order is null)
        {
            try
            {
                _world.SortSceneByTree(load.Scene);
                load.Order = _world.EntitiesIn(load.Scene);
            }
            catch (AbyssException)
            {
                // Taken away some other way, in between.
                Forget(load);
                return false;
            }

            if (enough())
            {
                return true;
            }
        }

        while (load.Shown < load.Order.Length)
        {
            int count = Math.Min(ShownAtOnce, load.Order.Length - load.Shown);
            _world.ShowSceneEntities(load.Order.AsSpan(load.Shown, count));
            load.Shown += count;

            lock (_gate)
            {
                load.Progress = Shown(load);
            }

            if (load.Shown < load.Order.Length && enough())
            {
                return true;
            }
        }

        // What is left - anything a game put in the scene since - and the scene.
        Show(load);
        return true;
    }

    /// <summary>How far a gradual load has got: its pieces built and the pieces it is shown in, of all of both.</summary>
    private static float Shown(Loaded load)
    {
        ISceneBuild building = load.Building!;
        int all = building.Pieces + Slices(building.Entities);
        return Math.Min(1f, (building.Done + Slices(load.Shown)) / (float)Math.Max(all, 1));
    }

    /// <summary>How many pieces a gradual show shows so many entities in.</summary>
    private static int Slices(int entities) => (entities + ShownAtOnce - 1) / ShownAtOnce;

    /// <summary>Shows a built scene, says what its file could not say exactly, and unloads the others for a single one.</summary>
    private void Show(Loaded load)
    {
        try
        {
            _world.SetSceneLoading(load.Scene, false);
        }
        catch (AbyssException)
        {
            Forget(load);
            return;
        }

        SceneLoad built = load.Building!.Result!;
        Log.Write(LogSeverity.Info, LogSource, $"loaded {load.Path}: {built.Entities.Count:N0} entities");
        foreach (string note in built.Notes)
        {
            Log.Write(LogSeverity.Warning, LogSource, $"{load.Path}: {note}");
        }

        lock (_gate)
        {
            _loads.Remove(load);
            _shown.Add(load.Scene.Value);
        }

        if (load.Mode != SceneMode.Single)
        {
            return;
        }

        foreach (SceneId other in _world.Scenes())
        {
            if (other != load.Scene && StateOf(other) is SceneState.Active or SceneState.None)
            {
                Unload(other, load.Pace);
            }
        }
    }

    /// <summary>
    /// Starts an unload the first time (hiding its scene unless gradual, and taking its list in reverse
    /// tree order) and despawns as much as the budget leaves.
    /// </summary>
    /// <remarks>
    /// Reverse tree order puts children before their parent, so no despawn takes more than its piece; and
    /// each comes off the end of its scene's list and its parent's, where Bevy looks first and nothing
    /// behind has to move. In join order, each despawn moved the rest of the list.
    /// </remarks>
    private void Continue(Unloaded unload, Func<bool> enough)
    {
        try
        {
            if (unload.Entities is null)
            {
                if (unload.Pace == ScenePace.AtOnce)
                {
                    _world.SetSceneLoading(unload.Scene, true);
                }

                _world.SortSceneByTree(unload.Scene);
                ulong[] entities = _world.EntitiesIn(unload.Scene);
                Array.Reverse(entities);
                unload.Entities = entities;
            }

            while (unload.At < unload.Entities.Length)
            {
                int count = Math.Min(DespawnedAtOnce, unload.Entities.Length - unload.At);
                CommandBuffer commands = _world.CreateCommandBuffer();
                commands.Despawn(unload.Entities.AsSpan(unload.At, count));
                _world.Apply(commands);
                unload.At += count;

                if (enough())
                {
                    return;
                }
            }

            _world.UnloadScene(unload.Scene);
        }
        catch (AbyssException)
        {
            // Gone already: there is nothing more to take away.
        }

        lock (_gate)
        {
            _unloads.Remove(unload);
        }
    }

    /// <summary>Takes a load off the list without saying anything: its scene went some other way.</summary>
    private void Forget(Loaded load)
    {
        lock (_gate)
        {
            _loads.Remove(load);
        }
    }

    /// <summary>Says why a load failed, and takes away what it had made.</summary>
    private void Failed(Loaded load, string why)
    {
        Log.Write(LogSeverity.Error, LogSource, $"{load.Path} could not be loaded: {why}");

        lock (_gate)
        {
            _loads.Remove(load);
            if (!Unloading(load.Scene))
            {
                _unloads.Add(new Unloaded(load.Scene, ScenePace.AtOnce));
            }
        }
    }

    /// <summary>Notes which scenes are shown now, for <see cref="StateOf"/>.</summary>
    private void Look()
    {
        _world.ScenesInto(_scenes);

        lock (_gate)
        {
            _shown.Clear();
            foreach (ulong scene in _scenes)
            {
                if (Find(new SceneId(scene)) is null && !Unloading(new SceneId(scene)))
                {
                    _shown.Add(scene);
                }
            }
        }
    }

    /// <summary>One scene being loaded.</summary>
    private sealed class Loaded(SceneId scene, string path, SceneMode mode, ScenePace pace)
    {
        public SceneId Scene { get; } = scene;

        public string Path { get; } = path;

        public SceneMode Mode { get; } = mode;

        public ScenePace Pace { get; } = pace;

        /// <summary>Everything in it, in tree order, as a gradual show took it; null until then.</summary>
        public ulong[]? Order { get; set; }

        /// <summary>How many of those a gradual show has shown.</summary>
        public int Shown { get; set; }

        /// <summary>Whether it waits, built, for <see cref="Activate"/>. Under the gate.</summary>
        public bool Hold { get; set; }

        /// <summary>Whether an unload asked for it while it loaded.</summary>
        public bool Dropped { get; set; }

        /// <summary>Its file, being read and parsed off the frame: a <see cref="SceneDocument"/> or a <see cref="SceneImage"/>.</summary>
        public Task<object>? Reading { get; set; }

        public ISceneBuild? Building { get; set; }

        /// <summary>How far it has got. Under the gate.</summary>
        public float Progress { get; set; }

        /// <summary>Whether every piece of it is built. Under the gate.</summary>
        public bool Built { get; set; }
    }

    /// <summary>One scene being unloaded.</summary>
    private sealed class Unloaded(SceneId scene, ScenePace pace)
    {
        public SceneId Scene { get; } = scene;

        public ScenePace Pace { get; } = pace;

        /// <summary>What was in it when it started to go, in tree order backwards, despawned a slice at a time; null until then.</summary>
        public ulong[]? Entities { get; set; }

        /// <summary>How many of those are despawned.</summary>
        public int At { get; set; }
    }
}
