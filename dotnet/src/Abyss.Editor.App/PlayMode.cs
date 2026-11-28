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

/// <summary>The game, played in the editor's own world.</summary>
/// <remarks>
/// <para>
/// <b>In the editor's world rather than a process of its own.</b> Played here, a game starts with
/// nothing to build or launch, and everything the editor shows - the hierarchy, the inspector, the
/// Logs panel - shows the game as it runs, and can change it. A game as it ships is still one built
/// and run on its own, which is where it is tried for real.
/// </para>
/// <para>
/// <b>Play</b> keeps what every entity holds (<see cref="WorldSnapshot"/>), builds a fresh
/// <see cref="Schedule"/> from the game's plugins, and lets the game's Rust systems run
/// (<see cref="World.GameMode"/>) from their startup on. <b>Stop</b> throws the schedule away and
/// puts every entity back as it was. <b>Pause</b> holds both halves of the game where they are, and
/// <b>Step</b> lets them have one frame.
/// </para>
/// <para>
/// <b>What always runs</b> - the plugins marked <see cref="ExecuteAlwaysAttribute"/>, and the Rust ones
/// named <c>#[execute_always]</c> - is built once, here, and runs on every frame the game is not
/// paused, before the rest of the game's. <b>The editor's own</b>, the plugins marked
/// <see cref="EditorOnlyAttribute"/>, are built once too, and run on every frame, paused or not,
/// after the rest. Each is a schedule of its own, registered before anything Play registers, so Stop
/// takes away what Play added and leaves them, ids and all.
/// </para>
/// <para>
/// <b>What they draw.</b> Every schedule here keeps what its systems draw with their gizmos
/// (<see cref="Schedule.DrawsGizmos"/>), for <see cref="Drawn"/> to hand the Scene panel: what the
/// game drew on the last frame it was let run, and what the editor's own plugins drew on this one.
/// </para>
/// <para>
/// A plugin that fails to build is said and left out, as a system that throws is reported and the
/// frame goes on: one broken plugin is not a reason to play nothing.
/// </para>
/// <para>
/// Everything here runs on the engine thread, inside a frame, reached through
/// <see cref="Host.Post"/> like the rest of the editor's changes to the world.
/// </para>
/// </remarks>
internal sealed class PlayMode : IDisposable
{
    private readonly World _world;
    private readonly ulong _camera;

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

    /// <summary>Starts playing the game.</summary>
    /// <param name="notes">What did not go as it should: a plugin that did not build, a value that cannot be put back.</param>
    public void Play(ICollection<string> notes)
    {
        if (IsPlaying)
        {
            return;
        }

        // The camera is the editor's, moved every frame and pointed at whichever window the Scene
        // panel is in; putting it back would point it at a window the panel may have left.
        _snapshot = _camera != 0 ? _world.Snapshot([_camera]) : _world.Snapshot();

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
        _world.GameMode = GameMode.Playing;
        State = PlayState.Playing;
    }

    /// <summary>Stops the game and puts every entity back as it was when it started.</summary>
    /// <returns>What putting it back did, or null if the game was not playing.</returns>
    public SnapshotRestore? Stop()
    {
        if (!IsPlaying)
        {
            return null;
        }

        _world.GameMode = GameMode.Editing;

        // The game's own stop first - its plugins' Stopping, its async code ended, nothing of it to
        // come back - and then what it added beside the world taken away, as the world is put back.
        _schedule?.Stop();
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
    /// Lets the game have one frame and holds it again - playing it first, held, if it was not.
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
            Play(notes);
        }

        State = PlayState.Paused;
        _world.GameMode = GameMode.Paused;
        _world.StepGame();
    }

    /// <summary>
    /// Runs the game's C# for one frame: what always runs unless it is paused, the rest if it is
    /// playing, and the editor's own whatever it is doing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Called from inside Bevy's <c>Update</c>, where the editor's frame runs, so the game's Rust
    /// systems in <c>Update</c> and after run later in the same frame and the ones before it ran
    /// earlier.
    /// </para>
    /// <para>
    /// <b>The engine says which</b>, through <see cref="World.GameMode"/>, rather than
    /// <see cref="State"/>: a step is a frame the engine starts, at the start of the frame, and
    /// ends at the start of the next, so a paused game plays for exactly the frames its Rust does.
    /// </para>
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
    /// it takes none. Each schedule's run from its first frame on (<see cref="Schedule.RunFixed"/>).
    /// </remarks>
    /// <param name="step">Seconds of the step: the project's Fixed Timestep.</param>
    public void Fixed(float step)
    {
        GameMode mode = _world.GameMode;
        if (mode != GameMode.Paused)
        {
            _always.RunFixed(step);

            if (mode == GameMode.Playing)
            {
                _schedule?.RunFixed(step);
            }
        }

        _editor.RunFixed(step);
    }

    /// <summary>
    /// Adds the lines the game's C# systems drew with their gizmos to <paramref name="into"/>: what
    /// always runs, then what Play built, then the editor's own, each as it last ran.
    /// </summary>
    /// <returns>How many lines were added.</returns>
    public int Drawn(List<GizmoSegment> into) =>
        _always.Drawn(into) + (_schedule?.Drawn(into) ?? 0) + _editor.Drawn(into);

    /// <summary>
    /// Takes the plugins a rebuilt game names in place of the ones it had, and builds what always
    /// runs and the editor's own again from them.
    /// </summary>
    /// <remarks>
    /// Every system the world has is let go of first - the editor runs none of its own, and the
    /// ones there are the old build's - so nothing is left holding the assembly the old plugins came
    /// from. Only while the game is edited: a rebuilt game is loaded when it is not playing.
    /// </remarks>
    /// <param name="plugins">What playing builds from now on.</param>
    /// <param name="notes">What did not go as it should: a plugin built now that did not build.</param>
    /// <exception cref="InvalidOperationException">The game is playing.</exception>
    public void Reload(IReadOnlyList<PlayedPlugin> plugins, ICollection<string> notes)
    {
        if (IsPlaying)
        {
            throw new InvalidOperationException("A game is loaded again when it is not playing.");
        }

        _starting.Clear();
        _always.Dispose();
        _editor.Dispose();
        _world.ClearSystems();

        _plugins = plugins;
        (_always, _editor) = BuildOpened(plugins, notes);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _schedule?.Dispose();
        _always.Dispose();
        _editor.Dispose();
        _snapshot?.Dispose();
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
