using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>One of the plugins the editor plays: what it is called, and how to make a fresh one.</summary>
/// <param name="Name">What it is called, in what the editor says.</param>
/// <param name="Create">Makes a fresh one.</param>
/// <param name="Always">Whether it runs while the game is edited too; see <see cref="ExecuteAlwaysAttribute"/>.</param>
/// <param name="EditorOnly">Whether it is the editor's alone; see <see cref="EditorOnlyAttribute"/>.</param>
internal sealed record PlayedPlugin(string Name, Func<IPlugin> Create, bool Always = false, bool EditorOnly = false)
{
    /// <summary>A plugin as an assembly names it.</summary>
    public static PlayedPlugin Named(AbyssPluginAttribute named)
    {
        ArgumentNullException.ThrowIfNull(named);
        return new PlayedPlugin(named.Plugin.Name, named.Create, named.ExecutesAlways && !named.IsEditorOnly, named.IsEditorOnly);
    }
}

/// <summary>When a part of the game's start is set up, in the order <see cref="PlayMode"/> starts a game in.</summary>
internal enum PlayPhase
{
    /// <summary>Before the game's code is loaded again: what the code finds as it registers, such as where the game's files are.</summary>
    Assets,

    /// <summary>After it, before the game's plugins begin: the game's settings, as a game on its own takes them.</summary>
    Settings,
}

/// <summary>
/// Something Play sets up for the game and Stop puts back for the editor, both sides together so neither is
/// left out of the other: see <see cref="PlayMode"/>.
/// </summary>
/// <param name="Name">What it is, in what the editor says where it fails.</param>
/// <param name="Phase">When it is set up.</param>
/// <param name="Starting">Sets the game's own up as the game starts; what did not go as it should goes in the notes.</param>
/// <param name="Stopped">Puts the editor's own back once the game has stopped and the world is put back; null where there is nothing to.</param>
internal sealed record PlayPart(string Name, PlayPhase Phase, Action<ICollection<string>> Starting, Action? Stopped = null);

/// <summary>
/// Where Play takes the game's code from: loaded afresh at each Play, so its static fields start as a game's on its
/// own do.
/// </summary>
/// <param name="ReadAgain">Reads the code afresh, changing nothing in the world: whether there is a fresh load to take.</param>
/// <param name="TakeAgain">Takes the fresh load in place of the loaded one, once nothing holds the old one, and gives the plugins it names.</param>
internal sealed record PlayCode(Func<ICollection<string>, bool> ReadAgain, Func<ICollection<string>, IReadOnlyList<PlayedPlugin>> TakeAgain);

/// <summary>The game, played in the editor's own world.</summary>
/// <remarks>
/// <para>
/// Played in the editor's world instead of its own process, a game starts with nothing to build or
/// launch, and the hierarchy, Inspector and Logs panel show and can change it as it runs. A shipped
/// game still runs on its own, which is where it is tested for real.
/// </para>
/// <para>
/// So a game started here starts as one on its own does, in one order, which this owns: Play and Step
/// alike set up what the game finds as it loads (<see cref="PlayPhase.Assets"/>), load its code afresh
/// (<see cref="Code"/>) - what holds the old load let go of first, the schedules built from it stopped and
/// the game ended (<see cref="World.EndGame"/>), and those schedules built again from the new one - set up
/// its settings (<see cref="PlayPhase.Settings"/>), snapshot every entity (<see cref="WorldSnapshot"/>),
/// build a fresh <see cref="Schedule"/> from its plugins and let its Rust systems run from their startup
/// (<see cref="World.GameMode"/>). Stop goes back in the opposite order: the game's schedule stopped, the
/// game ended, what Play added taken away and every entity put back, and then what each part set up put
/// back, the last set up first. Each part says both what it sets up and what it puts back
/// (<see cref="PlayPart"/>). Pause holds both halves of the game, and Step lets them run one frame.
/// </para>
/// <para>
/// What always runs (plugins marked <see cref="ExecuteAlwaysAttribute"/> and Rust ones marked
/// <c>#[execute_always]</c>) is built once here and runs every unpaused frame, before the rest of the
/// game. The editor's own plugins (<see cref="EditorOnlyAttribute"/>) are also built once and run
/// every frame, paused or not, after the rest. Each is its own schedule, registered before anything
/// Play registers, so Stop removes what Play added and leaves them, ids and all. Stopping one of them
/// stops it alone; the game ends only as it stops or its code is let go of.
/// </para>
/// <para>
/// Every schedule keeps what its systems draw with gizmos (<see cref="Schedule.DrawsGizmos"/>) for
/// <see cref="Drawn"/> to hand to the Scene panel: what the game drew in the last frame it ran, and
/// what the editor's plugins drew in this one.
/// </para>
/// <para>
/// A plugin or a part that fails is reported and left out, as a throwing system is reported and the
/// frame goes on. Everything here runs on the engine thread inside a frame, reached through
/// <see cref="Host.Post"/> like the editor's other changes to the world.
/// </para>
/// </remarks>
internal sealed class PlayMode : IDisposable
{
    private readonly World _world;
    private readonly ulong _camera;
    private readonly List<PlayPart> _parts = [];

    private IReadOnlyList<PlayedPlugin> _plugins;
    private Schedule _always;
    private Schedule _editor;
    private WorldSnapshot? _snapshot;
    private Schedule? _schedule;
    private int _systemsBeforePlay;
    private long _servicesBeforePlay;

    // Each schedule's start, until it has started: its plugins' BeforeFirstScene, then Started.
    private readonly List<(Schedule Schedule, Task Starting)> _starting = [];

    private ISystemTimings? _timings;

    /// <summary>
    /// What is told each of the game's systems' runs, for the Profiler; null while nothing profiles.
    /// Every schedule's: what always runs, the editor's own, and Play's, as each is built.
    /// </summary>
    public ISystemTimings? Timings
    {
        get => _timings;
        set
        {
            _timings = value;
            _always.Timings = value;
            _editor.Timings = value;
            if (_schedule is not null)
            {
                _schedule.Timings = value;
            }
        }
    }

    /// <summary>
    /// Opens the game without playing it: nothing of it runs until <see cref="Play"/>, but what
    /// always runs and the editor's own.
    /// </summary>
    /// <param name="world">The editor's world, before its first frame.</param>
    /// <param name="plugins">What playing builds, each time, and what always runs and the editor's own, built now.</param>
    /// <param name="camera">The camera the editor looks through, which Stop leaves where it is.</param>
    /// <param name="notes">What did not go as it should: a plugin built now that did not build.</param>
    public PlayMode(World world, IReadOnlyList<PlayedPlugin> plugins, ulong camera, ICollection<string> notes)
    {
        _world = world;
        _plugins = plugins;
        _camera = camera;

        // Before the first frame, which would otherwise be the game's first: a game on its own
        // plays from the start, and one being edited must not.
        _world.GameMode = GameMode.Editing;

        (_always, _editor) = BuildOpened(plugins, notes);
    }

    /// <summary>Where the editor is.</summary>
    public PlayState State { get; private set; }

    /// <summary>Whether the game is playing, held or not.</summary>
    public bool IsPlaying => State != PlayState.Editing;

    /// <summary>Where each start takes the game's code from, afresh; null to play with the code loaded, as it is.</summary>
    public PlayCode? Code { get; set; }

    /// <summary>
    /// Adds a part to what a start sets up and Stop puts back: set up in its phase, after the parts of that
    /// phase added before it, and put back before them.
    /// </summary>
    public void Join(PlayPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        _parts.Add(part);
    }

    /// <summary>Starts playing the game.</summary>
    /// <param name="notes">What did not go as it should: a plugin that did not build, a value that cannot be put back.</param>
    public void Play(ICollection<string> notes)
    {
        if (IsPlaying)
        {
            return;
        }

        Start(notes);
        _world.GameMode = GameMode.Playing;
        State = PlayState.Playing;
    }

    /// <summary>Stops the game and puts every entity back as it was when it started, then what each part set up.</summary>
    /// <returns>What putting it back did, or null if the game was not playing.</returns>
    public SnapshotRestore? Stop()
    {
        if (!IsPlaying)
        {
            return null;
        }

        _world.GameMode = GameMode.Editing;

        // The game's own stop first - its plugins' Stopping, its async code ended, nothing of it to
        // come back - and the game ended with it, its interface and the settings it shared let go of;
        // then what it added beside the world taken away, as the world is put back.
        _schedule?.Stop();
        _world.EndGame();
        _starting.RemoveAll(start => start.Schedule == _schedule);
        _schedule?.Dispose();
        _schedule = null;
        _world.Services.RollBack(_servicesBeforePlay);

        // What Play registered, and nothing from before it: the engine's own systems, what always
        // runs and the editor's own keep their ids, so the schedules that run them still name them.
        _world.ClearSystemsAfter(_systemsBeforePlay);

        // Whatever the game was loading or unloading is dropped as it is: putting the world back takes
        // away what a load had built, and gives back what an unload had taken.
        _world.SceneLoader.Forget();

        SnapshotRestore restored = _snapshot!.Restore();
        _snapshot.Dispose();
        _snapshot = null;
        State = PlayState.Editing;

        // And the editor's own back, the last part set up put back first.
        foreach (PlayPart part in Ordered().Reverse())
        {
            if (part.Stopped is { } stopped)
            {
                Run(part, stopped, notes: null);
            }
        }

        return restored;
    }

    /// <summary>Holds the game on the frame it is on, or lets it go.</summary>
    public void Pause(bool paused)
    {
        if (!IsPlaying)
        {
            return;
        }

        State = paused ? PlayState.Paused : PlayState.Playing;
        _world.GameMode = paused ? GameMode.Paused : GameMode.Playing;
    }

    /// <summary>
    /// Lets the game have one frame and holds it again - started first, held, if it was not, as Play
    /// starts it.
    /// </summary>
    /// <remarks>
    /// The frame is the next whole one, which the engine starts before Bevy moves the game's clock
    /// on, so the clock moves on by that frame and no further (<see cref="World.StepGame"/>). Until
    /// then the game is held, as it is again from the start of the frame after.
    /// </remarks>
    public void Step(ICollection<string> notes)
    {
        if (!IsPlaying)
        {
            Start(notes);
        }

        State = PlayState.Paused;
        _world.GameMode = GameMode.Paused;
        _world.StepGame();
    }

    /// <summary>
    /// Runs the game's C# for one frame: what always runs unless paused, the rest while playing, and the
    /// editor's own in any state.
    /// </summary>
    /// <remarks>
    /// Called inside Bevy's <c>Update</c>, where the editor's frame runs, so the game's Rust systems in
    /// <c>Update</c> and later run after it in the same frame, and earlier ones before it. Which parts run
    /// is decided by the engine through <see cref="World.GameMode"/>, not by <see cref="State"/>: a step
    /// is a frame the engine starts at the start of the frame and ends at the start of the next, so a
    /// paused game plays exactly the frames its Rust does.
    /// </remarks>
    public void Frame(float delta)
    {
        GameMode mode = _world.GameMode;

        // The game's own time - held while paused, scaled, no more than the largest step - where the
        // engine runs the world's frames and so keeps its clock; the editor's own runs on the real.
        float played = _world.Time.HasClock ? _world.Time.DeltaTime : delta;

        // What the game's async code awaited and has come, before its systems run; its frames and
        // its seconds stand still while it is paused.
        _world.StepAsync(played, paused: mode == GameMode.Paused);
        Started();

        if (mode != GameMode.Paused)
        {
            _always.Run(played);

            if (mode == GameMode.Playing)
            {
                _schedule?.Run(played);
            }
        }

        _editor.Run(delta);
    }

    /// <summary>
    /// Runs the game's fixed systems for one step of its fixed clock: what always runs unless the
    /// game is paused, the rest if it is playing, and the editor's own whatever it is doing.
    /// </summary>
    /// <remarks>
    /// Called from inside Bevy's <c>FixedUpdate</c>, once for each step the game's clock has moved on
    /// by since the last, before the frame's <see cref="Frame"/>; a paused game's clock is held, so
    /// it takes none. Each schedule's run from its first frame on, and as one step: every one's
    /// input systems before any one's fixed systems (<see cref="Schedule.RunStep"/>).
    /// </remarks>
    /// <param name="step">Seconds of the step: the project's Fixed Timestep.</param>
    public void Fixed(float step)
    {
        GameMode mode = _world.GameMode;
        Schedule.RunStep(
            step,
            mode != GameMode.Paused ? _always : null,
            mode == GameMode.Playing ? _schedule : null,
            _editor);
    }

    /// <summary>
    /// Adds the lines the game's C# systems drew with their gizmos to <paramref name="into"/>: what
    /// always runs, then what Play built, then the editor's own, each as it last ran.
    /// </summary>
    /// <returns>How many lines were added.</returns>
    public int Drawn(List<GizmoSegment> into) =>
        _always.Drawn(into) + (_schedule?.Drawn(into) ?? 0) + _editor.Drawn(into);

    /// <summary>
    /// Loads the game's code again while it is edited, and builds what always runs and the editor's own from
    /// it: what holds the old load let go of first (<see cref="LetGoOfCode"/>), then <paramref name="load"/>
    /// loads the new one and gives the plugins it names - the old ones where it could not load it.
    /// </summary>
    /// <param name="load">Loads the game's code, nothing holding the old load any more, and gives the plugins it names.</param>
    /// <param name="notes">What did not go as it should: a plugin built now that did not build.</param>
    /// <exception cref="InvalidOperationException">The game is playing.</exception>
    public void Reload(Func<IReadOnlyList<PlayedPlugin>> load, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(load);
        if (IsPlaying)
        {
            throw new InvalidOperationException("A game is loaded again when it is not playing.");
        }

        LetGoOfCode();
        _plugins = load();
        (_always, _editor) = BuildOpened(_plugins, notes);
    }

    /// <summary>Builds what always runs and the editor's own again from <paramref name="plugins"/>, which are loaded already; see <see cref="Reload(Func{IReadOnlyList{PlayedPlugin}}, ICollection{string})"/>.</summary>
    /// <exception cref="InvalidOperationException">The game is playing.</exception>
    public void Reload(IReadOnlyList<PlayedPlugin> plugins, ICollection<string> notes) => Reload(() => plugins, notes);

    /// <inheritdoc/>
    public void Dispose()
    {
        _schedule?.Dispose();
        _always.Dispose();
        _editor.Dispose();
        _snapshot?.Dispose();

        // The game ends with the editor: the settings it shared saved, as a game on its own saves them as it
        // quits.
        try
        {
            _world.EndGame();
        }
        catch (ObjectDisposedException)
        {
            // The world went first, and the game with it.
        }
    }

    /// <summary>
    /// Starts the game, in the order a game on its own starts: where it loads from, its code afresh, its
    /// settings, then its schedule built and begun, every entity kept to be put back at Stop.
    /// </summary>
    private void Start(ICollection<string> notes)
    {
        Readied(PlayPhase.Assets, notes);

        // Its code afresh, so its static fields start as a game's on its own: what holds the old load let
        // go of before the new one is taken, which registers its documents' classes, loading what they
        // make, and then what always runs and the editor's own built again from it.
        if (Code is { } code && code.ReadAgain(notes))
        {
            LetGoOfCode();
            _plugins = code.TakeAgain(notes);
            (_always, _editor) = BuildOpened(_plugins, notes);
        }

        Readied(PlayPhase.Settings, notes);

        // The camera is the editor's, moved every frame and pointed at whichever window the Scene
        // panel is in; putting it back would point it at a window the panel may have left.
        _snapshot = _camera != 0 ? _world.SnapshotForPlay([_camera]) : _world.SnapshotForPlay();

        foreach (string component in _snapshot.Unkept)
        {
            notes.Add($"'{component}' cannot be put back on Stop, so what the game does to it stays.");
        }

        _systemsBeforePlay = _world.SystemCount;
        _servicesBeforePlay = _world.Services.Mark();
        _schedule = new Schedule(_world) { DrawsGizmos = true, Timings = _timings };
        Build(_schedule, _plugins.Where(plugin => !plugin.Always && !plugin.EditorOnly), notes);
        Begin(_schedule);

        _world.RestartGame();
    }

    /// <summary>
    /// Lets go of everything built from the game's code, so nothing holds its load as another is taken: what
    /// always runs and the editor's own stopped and their systems taken away - the editor runs none of its own,
    /// and the ones there are the old load's - and the game ended, its interface's classes and the settings
    /// it shared let go of.
    /// </summary>
    private void LetGoOfCode()
    {
        _starting.Clear();
        _always.Dispose();
        _editor.Dispose();
        _world.ClearSystems();
        _world.EndGame();
    }

    /// <summary>Sets up each part of <paramref name="phase"/> for the game, in the order they joined.</summary>
    private void Readied(PlayPhase phase, ICollection<string> notes)
    {
        foreach (PlayPart part in _parts.Where(part => part.Phase == phase))
        {
            Run(part, () => part.Starting(notes), notes);
        }
    }

    /// <summary>The parts in the order a start sets them up: by phase, then in the order they joined.</summary>
    private IEnumerable<PlayPart> Ordered() => _parts.OrderBy(part => part.Phase);

    /// <summary>Runs what a part does, saying where it failed rather than leaving the start or the stop half done.</summary>
    private static void Run(PlayPart part, Action does, ICollection<string>? notes)
    {
        try
        {
            does();
        }
        catch (Exception failed)
        {
            string said = $"{part.Name} could not be set up or put back: {failed.Message}";
            if (notes is not null)
            {
                notes.Add(said);
            }
            else
            {
                Log.Write(LogSeverity.Warning, "editor", said);
            }
        }
    }

    /// <summary>What is built when the game is opened: what always runs, then the editor's own.</summary>
    private (Schedule Always, Schedule Editor) BuildOpened(IReadOnlyList<PlayedPlugin> plugins, ICollection<string> notes)
    {
        var always = new Schedule(_world) { DrawsGizmos = true, Timings = _timings };
        Build(always, plugins.Where(plugin => plugin.Always && !plugin.EditorOnly), notes);

        var editor = new Schedule(_world) { DrawsGizmos = true, Timings = _timings };
        Build(editor, plugins.Where(plugin => plugin.EditorOnly), notes);

        // What runs while the game is edited starts as the editor opens it, the scene open already.
        Begin(always);
        Begin(editor);
        return (always, editor);
    }

    /// <summary>Starts a schedule's plugins - each one's BeforeFirstScene - to be Started once they are over; in the editor, the scene open is what plays.</summary>
    private void Begin(Schedule schedule) => _starting.Add((schedule, schedule.Begin(null, inEditor: true, out _)));

    /// <summary>Each schedule whose plugins' starts are over: Started, and its flows with it.</summary>
    private void Started()
    {
        for (int at = _starting.Count - 1; at >= 0; at--)
        {
            (Schedule schedule, Task starting) = _starting[at];
            if (starting.IsCompleted)
            {
                _starting.RemoveAt(at);
                schedule.Started();
            }
        }
    }

    /// <summary>Builds each plugin into a schedule, saying which did not build.</summary>
    private static void Build(Schedule schedule, IEnumerable<PlayedPlugin> plugins, ICollection<string> notes)
    {
        foreach (PlayedPlugin plugin in plugins)
        {
            try
            {
                schedule.AddPlugin(plugin.Create());
            }
            catch (Exception failed)
            {
                string what = plugin.Always || plugin.EditorOnly ? "running" : "playing";
                notes.Add($"{plugin.Name} could not be built, so it is not {what}: {failed.Message}");
            }
        }
    }
}
