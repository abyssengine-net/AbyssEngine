using System.Collections.Concurrent;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// Game code that runs between frames on the engine thread (a flow, a plugin's start hook), and what
/// it can await there: the next frame, seconds of game time, a load.
/// </summary>
/// <remarks>
/// <para>
/// Whatever it awaits, it resumes on the engine thread between frames, where it has the world to
/// itself: after <c>await http.GetStringAsync(url)</c> it may spawn, load and write as freely as before.
/// The request itself runs wherever .NET runs it; only the continuation comes back, once a frame,
/// before the systems run.
/// </para>
/// <para>
/// It stops with the game: <see cref="Stopping"/> is canceled when the game stops (Stop in the editor,
/// quitting, a script rebuild), and pending awaits never resume, so no line after an <c>await</c> runs
/// against a world that has moved on. Pass the token to whatever accepts one, such as
/// <see cref="System.Net.Http.HttpClient"/>, so the wait ends too.
/// </para>
/// </remarks>
public abstract partial class GameCode
{
    private readonly GameSession _session;

    private protected GameCode(World world, GameSession session)
    {
        World = world;
        _session = session;
    }

    /// <summary>The world, the code's own between frames.</summary>
    public World World { get; }

    /// <summary>Canceled when the game stops: Stop in the editor, quitting, or the game's scripts built again.</summary>
    public CancellationToken Stopping => _session.Stopping;

    /// <summary>The world's assets, as a system reaches them: loaded by address or by path.</summary>
    public AssetAccess Assets => new(World);

    /// <summary>The world's scenes, as a system reaches them: loaded by address or by path.</summary>
    public SceneAccess Scenes => new(World);

    /// <summary>The world's packs: one mounted over the others, and taken away again.</summary>
    public PackAccess Packs => new(World);

    /// <summary>Waits for the next frame of the game's: comes back once, before its systems run.</summary>
    public Task NextFrame()
    {
        long frame = _session.Frame;
        return _session.Until(() => _session.Frame > frame);
    }

    /// <summary>Waits for <paramref name="seconds"/> of the game's time, which does not pass while it is paused.</summary>
    public Task Seconds(float seconds)
    {
        float left = seconds;
        return _session.Until(() => (left -= _session.Delta) <= 0f);
    }

    /// <summary>Waits until <paramref name="done"/> says so, asking it once a frame.</summary>
    public Task Until(Func<bool> done)
    {
        ArgumentNullException.ThrowIfNull(done);
        return _session.Until(done);
    }

    /// <summary>Waits for a prefab's load to end, and says how: <see cref="AssetState.Loaded"/> or <see cref="AssetState.Failed"/>.</summary>
    public Task<AssetState> Loaded(PrefabId prefab) => LoadEnded(() => World.StateOf(prefab));

    /// <summary>Waits for a mesh's load to end, and says how.</summary>
    public Task<AssetState> Loaded(MeshId mesh) => LoadEnded(() => World.StateOf(mesh));

    /// <summary>Waits for a material's load to end, and says how.</summary>
    public Task<AssetState> Loaded(MaterialId material) => LoadEnded(() => World.StateOf(material));

    /// <summary>Waits for an image's load to end, and says how.</summary>
    public Task<AssetState> Loaded(ImageId image) => LoadEnded(() => World.StateOf(image));

    /// <summary>Waits for a sound clip's load to end, and says how.</summary>
    public Task<AssetState> Loaded(AudioClipId clip) => LoadEnded(() => World.StateOf(clip));

    /// <summary>
    /// Waits for a scene's load to end, and says how: <see cref="SceneState.Active"/>,
    /// <see cref="SceneState.Ready"/> for one held, or <see cref="SceneState.None"/> for one that failed.
    /// </summary>
    public async Task<SceneState> Loaded(SceneId scene)
    {
        await _session.Until(() => World.SceneLoader.StateOf(scene) != SceneState.Loading).ConfigureAwait(true);
        return World.SceneLoader.StateOf(scene);
    }

    /// <summary>Waits for a scene to be gone, unloaded or never loaded.</summary>
    public Task Unloaded(SceneId scene) => _session.Until(() => World.SceneLoader.StateOf(scene) == SceneState.None);

    /// <summary>
    /// The next event of type <typeparamref name="T"/> a clip fires on <paramref name="animator"/>:
    /// awaited, it is the event, its struct as the clip's timeline set it.
    /// </summary>
    /// <typeparam name="T">The event's struct, marked <see cref="AnimationEventAttribute"/>.</typeparam>
    /// <param name="animator">The animator: a model's instance's root.</param>
    public async Task<Fired<T>> AnimationEvent<T>(ulong animator)
        where T : unmanaged
    {
        Fired<T> next = default;
        await _session.Until(() =>
        {
            foreach (Fired<T> fired in World.FiredEvents<T>())
            {
                if (fired.Animator == animator)
                {
                    next = fired;
                    return true;
                }
            }

            return false;
        }).ConfigureAwait(true);
        return next;
    }

    /// <summary>
    /// Plays a clip on an animator, as <see cref="World.Play"/> does, and waits for it to end: true
    /// once it has played to its end, false once it was stopped, replaced, or refused for one of a
    /// higher priority playing on its layer - <c>if (await Play(fox, attack, layer: "Upper", priority: 5))</c>.
    /// One that loops ends only as it is stopped or replaced.
    /// </summary>
    /// <param name="animator">The animator.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="fade">How long it takes to come in, in seconds; zero or more.</param>
    /// <param name="loop">Whether it loops; null for as the clip says.</param>
    /// <param name="layer">The controller's layer it plays on, by its name; null for the first.</param>
    /// <param name="priority">How much it matters: one playing on its layer is replaced only by one as high or higher.</param>
    /// <exception cref="AbyssException">The animator is not there, the clip id names none, or the fade is no time.</exception>
    public Task<bool> Play(ulong animator, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0) =>
        Ended(World.Play(animator, clip, fade, loop, layer, priority));

    /// <summary>
    /// Waits for an action to end: true once it has played to its end, false once it was stopped,
    /// replaced or refused, or its animator is gone.
    /// </summary>
    /// <param name="action">The action, as <see cref="World.Play"/> gave it.</param>
    public async Task<bool> Ended(AnimationAction action)
    {
        await _session.Until(() => StateOf(action) != ActionState.Playing).ConfigureAwait(true);
        return StateOf(action) == ActionState.Played;
    }

    /// <summary>How an action is getting on: <see cref="ActionState.Unknown"/> once its animator is gone.</summary>
    private ActionState StateOf(AnimationAction action)
    {
        try
        {
            return World.StateOf(action);
        }
        catch (AbyssException)
        {
            return ActionState.Unknown;
        }
    }

    private async Task<AssetState> LoadEnded(Func<AssetState> state)
    {
        await _session.Until(() => state() != AssetState.Loading).ConfigureAwait(true);
        return state();
    }
}

/// <summary>
/// A sequence of a game's that goes on over frames - waves of enemies, a level coming in, a door
/// opening - written as one async method: what <see cref="Schedule.AddFlow"/> runs once the game has
/// started. See <see cref="GameCode"/>.
/// </summary>
public sealed class Flow : GameCode
{
    internal Flow(World world, GameSession session, string name)
        : base(world, session)
    {
        Name = name;
    }

    /// <summary>What it is called, which what it says in the log is said under.</summary>
    public string Name { get; }
}

/// <summary>
/// The game starting: what a plugin's <see cref="IPlugin.BeforeFirstScene"/> is given, before any
/// scene is read - to read a save, sign in, fetch what the game is set up with, and choose the
/// scene it opens. See <see cref="GameCode"/>.
/// </summary>
public sealed class GameStart : GameCode
{
    internal GameStart(World world, GameSession session, SceneAddress? firstScene, bool inEditor)
        : base(world, session)
    {
        FirstScene = firstScene;
        InEditor = inEditor;
    }

    /// <summary>
    /// The scene the game opens, by its key: its build's first, until a plugin says another - a scene's
    /// key the build wrote, <c>Addresses.Scenes.Title</c>, or one made from its identity,
    /// <c>SceneAddress.FromId(id)</c> - or null for none. In the editor, which plays the scene that is open,
    /// it is null, and what is set here is passed over.
    /// </summary>
    public SceneAddress? FirstScene { get; set; }

    /// <summary>Whether the game is played in the editor, from the scene open there, rather than built.</summary>
    public bool InEditor { get; }
}

/// <summary>
/// One run of a game's code - a schedule's, from its first flow or start until it is stopped - and
/// what its awaits come back to: a <see cref="SynchronizationContext"/> of its own, run on the
/// engine thread once a frame, and the waits its code asked for.
/// </summary>
/// <remarks>
/// <b>Ended, it is gone</b>: its token canceled, what was posted to it dropped and what was waiting
/// on it never let go of, so no code of a stopped game runs again.
/// </remarks>
internal sealed class GameSession
{
    private const string Source = "async";

    private readonly CancellationTokenSource _stopping = new();
    private readonly Context _context;
    private readonly List<(Func<bool> Done, TaskCompletionSource Waiting)> _waits = [];
    private readonly Lock _gate = new();

    internal GameSession() => _context = new Context(this);

    /// <summary>Canceled when it ends.</summary>
    public CancellationToken Stopping => _stopping.Token;

    /// <summary>Whether it has ended.</summary>
    public bool Ended { get; private set; }

    /// <summary>The game frames it has seen, counted as they pass: none while paused.</summary>
    public long Frame { get; private set; }

    /// <summary>The game's time the frame being stepped took, in seconds; nothing while paused.</summary>
    public float Delta { get; private set; }

    /// <summary>A wait, let go of once <paramref name="done"/> says so, asked once a frame on the engine thread.</summary>
    public Task Until(Func<bool> done)
    {
        // Let go of asynchronously, so what follows the await is posted to the context it came from
        // and run as the rest of a step is, rather than inside the step that let it go.
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (!Ended)
            {
                _waits.Add((done, waiting));
            }
        }

        return waiting.Task;
    }

    /// <summary>Runs <paramref name="code"/> of the game's on the engine thread now, what it awaits coming back to this session.</summary>
    public void Within(Action code)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(_context);
        try
        {
            code();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    /// <summary>Runs code of the game's on the engine thread, its awaits coming back to this session; what it throws is said in the log.</summary>
    /// <param name="start">The code, started now.</param>
    /// <param name="what">What it is, as the log names it: <c>the flow Waves</c>.</param>
    public Task Run(Func<Task> start, string what)
    {
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(_context);
        try
        {
            Task running = start();
            _ = running.ContinueWith(
                ran => Said(ran.Exception!.InnerException ?? ran.Exception, what),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return running;
        }
        catch (Exception failed)
        {
            Said(failed, what);
            return Task.FromException(failed);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    /// <summary>
    /// One frame: the game's time moved on unless it is paused, every wait that is over let go of,
    /// and what was posted since the last step run - on the engine thread, between frames.
    /// </summary>
    public void Step(float delta, bool paused)
    {
        if (Ended)
        {
            return;
        }

        Delta = paused ? 0f : delta;
        if (!paused)
        {
            Frame++;
        }

        (Func<bool> Done, TaskCompletionSource Waiting)[] waits;
        lock (_gate)
        {
            waits = [.. _waits];
        }

        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(_context);
        try
        {
            foreach ((Func<bool> done, TaskCompletionSource waiting) in waits)
            {
                bool over;
                try
                {
                    over = done();
                }
                catch (Exception failed)
                {
                    over = true;
                    waiting.TrySetException(failed);
                }

                if (over)
                {
                    lock (_gate)
                    {
                        _waits.Remove((done, waiting));
                    }

                    waiting.TrySetResult();
                }
            }

            _context.Run();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    /// <summary>Ends it: its token canceled, and nothing of it run again.</summary>
    public void End()
    {
        lock (_gate)
        {
            if (Ended)
            {
                return;
            }

            Ended = true;
            _waits.Clear();
        }

        _context.Drop();
        try
        {
            _stopping.Cancel();
        }
        catch (AggregateException failed)
        {
            Said(failed, "what was registered with the game's stopping");
        }
    }

    private static void Said(Exception failed, string what)
    {
        if (failed is OperationCanceledException)
        {
            return;
        }

        Log.Write(LogSeverity.Error, Source, $"{what} failed: {failed}");
    }

    /// <summary>What an await of the session's comes back to: posted here, and run as the session is stepped.</summary>
    private sealed class Context(GameSession session) : SynchronizationContext
    {
        private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posted = new();

        public override void Post(SendOrPostCallback d, object? state)
        {
            if (!session.Ended)
            {
                _posted.Enqueue((d, state));
            }
        }

        public override void Send(SendOrPostCallback d, object? state) =>
            throw new NotSupportedException("A game's code waits for the engine thread; it does not block on it.");

        public override SynchronizationContext CreateCopy() => this;

        /// <summary>Runs what was posted before it started; what that posts runs at the next step.</summary>
        public void Run()
        {
            for (int left = _posted.Count; left > 0 && !session.Ended && _posted.TryDequeue(out var posted); left--)
            {
                try
                {
                    posted.Callback(posted.State);
                }
                catch (Exception failed)
                {
                    Said(failed, "a game's code after an await");
                }
            }
        }

        public void Drop() => _posted.Clear();
    }
}

/// <summary>Every session of the world's that is still going, stepped once a frame.</summary>
internal sealed class GameSessions
{
    private readonly List<GameSession> _live = [];
    private readonly Lock _gate = new();

    public GameSession Begin()
    {
        var session = new GameSession();
        lock (_gate)
        {
            _live.Add(session);
        }

        return session;
    }

    public void End(GameSession session)
    {
        session.End();
        lock (_gate)
        {
            _live.Remove(session);
        }
    }

    public void Step(float delta, bool paused)
    {
        GameSession[] live;
        lock (_gate)
        {
            live = [.. _live];
        }

        foreach (GameSession session in live)
        {
            session.Step(delta, paused);
        }
    }

    public void EndAll()
    {
        GameSession[] live;
        lock (_gate)
        {
            live = [.. _live];
            _live.Clear();
        }

        foreach (GameSession session in live)
        {
            session.End();
        }
    }
}

public sealed partial class World
{
    private readonly GameSessions _sessions = new();

    /// <summary>The objects a game keeps that are no data of the ECS's - a web client, a save system - found by their type. See <see cref="Abyss.Core.Services"/>.</summary>
    public Services Services { get; } = new();

    internal GameSessions Sessions => _sessions;

    /// <summary>
    /// The session of the game playing, which its interface's classes hear what happened in: none
    /// before a game plays, and one that has ended once it stops. Its schedule sets it as the game
    /// begins.
    /// </summary>
    internal GameSession? Playing { get; set; }

    /// <summary>
    /// Moves a game's async code along, once a frame on the engine thread before the systems run:
    /// what it waits for that is over let go of, and what follows an await whose task has finished
    /// run. Its waits for frames and for seconds stand still while <paramref name="paused"/>.
    /// </summary>
    /// <param name="delta">The game's time the frame takes, in seconds.</param>
    /// <param name="paused">Whether the game is paused.</param>
    public void StepAsync(float delta, bool paused = false)
    {
        ThrowIfDisposed();

        // What the page said since, in a browser: calls to it that settled, their tasks finished,
        // and its calls to the game's [JSExport] methods run, where the world is the game's; then
        // .NET's timers that are due and the thread pool's work, which nothing else runs there.
        if (Browser.IsHost)
        {
            JSCalls.Step();
            Browser.Step();
        }

        // And what Java said, on Android: calls to it that settled, their tasks finished, the game's
        // [JavaExport] methods bound, and Java's calls to them run.
        if (Android.IsHost)
        {
            JavaCalls.Step();
        }

        // And what Swift said, on iOS: calls to it that settled, their tasks finished, and its calls to
        // the game's [SwiftExport] methods run.
        if (IOS.IsHost)
        {
            SwiftCalls.Step();
        }

        // What arrived of its add-ons' downloads, so a flow waiting on one goes on this step.
        _downloads?.Step();

        // The interface first, so a flow waiting on a click hears it this step; while editing, its
        // documents are previews. Its classes run in the game's session, as a flow does.
        if (Playing is { Ended: false } playing)
        {
            playing.Within(Ui.Step);
        }
        else
        {
            Ui.Step();
        }

        _sessions.Step(delta, paused);
    }
}

/// <summary>Running a game's async code; see <see cref="Flow"/> and <see cref="IPlugin"/>.</summary>
public sealed partial class Schedule
{
    private readonly List<IPlugin> _plugins = [];
    private readonly List<(string Name, Func<Flow, Task> Body)> _flows = [];
    private GameSession? _session;
    private bool _started;
    private bool _stopped;

    /// <summary>Canceled when this schedule's game stops: Stop in the editor, quitting, the game's scripts built again.</summary>
    public CancellationToken Stopping => Session.Stopping;

    internal GameSession Session => _session ??= _world.Sessions.Begin();

    /// <summary>
    /// Adds a flow: an async method of the game's, run once the game has started - after every
    /// plugin's <see cref="IPlugin.BeforeFirstScene"/>, the first scene active - on the engine thread,
    /// awaiting frames, seconds and loads, and stopped with the game. See <see cref="Abyss.Core.Flow"/>.
    /// </summary>
    /// <param name="name">What it is called.</param>
    /// <param name="body">The flow.</param>
    public void AddFlow(string name, Func<Flow, Task> body)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(body);
        if (_fixedOf is not null)
        {
            _fixedOf.AddFlow(name, body);
            return;
        }

        _flows.Add((name, body));
        if (_started && !_stopped)
        {
            Start(name, body);
        }
    }

    /// <summary>
    /// Starts the game: every plugin's <see cref="IPlugin.BeforeFirstScene"/>, one after another in
    /// the order they were built, each awaited before the next. What it gives back is over when
    /// they all are; what one throws is said in the log, and the next goes on. What runs a game
    /// calls it - the engine's player, and the editor at Play - and loads the first scene after.
    /// </summary>
    /// <param name="firstScene">The scene the build opens, which a plugin may change; null for none.</param>
    /// <param name="inEditor">Whether the editor plays it, from the scene open there.</param>
    /// <param name="start">What the plugins are given, and say the first scene in.</param>
    public Task Begin(SceneAddress? firstScene, bool inEditor, out GameStart start)
    {
        var made = new GameStart(_world, Session, firstScene, inEditor);
        start = made;
        _world.Playing = Session;
        IPlugin[] plugins = [.. _plugins];

        return Session.Run(
            async () =>
            {
                foreach (IPlugin plugin in plugins)
                {
                    try
                    {
                        await plugin.BeforeFirstScene(made).ConfigureAwait(true);
                    }
                    catch (Exception failed) when (failed is not OperationCanceledException)
                    {
                        Log.Write(LogSeverity.Error, LogSource, $"{plugin.GetType().Name} could not start: {failed}");
                    }
                }
            },
            "the game's start");
    }

    /// <summary>The game has started, its first scene active: every plugin's <see cref="IPlugin.Started"/>, then its flows.</summary>
    public void Started()
    {
        if (_started || _stopped)
        {
            return;
        }

        _started = true;
        foreach (IPlugin plugin in _plugins)
        {
            try
            {
                plugin.Started(_world);
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"{plugin.GetType().Name} could not start: {failed}");
            }
        }

        foreach ((string name, Func<Flow, Task> body) in _flows)
        {
            Start(name, body);
        }
    }

    /// <summary>
    /// Stops the game: every plugin's <see cref="IPlugin.Stopping"/>, then its async code - its token
    /// canceled, and nothing it was waiting for come back. Once; disposing does it too.
    /// </summary>
    public void Stop()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;
        foreach (IPlugin plugin in _plugins)
        {
            try
            {
                plugin.Stopping(_world);
            }
            catch (Exception failed)
            {
                Log.Write(LogSeverity.Error, LogSource, $"{plugin.GetType().Name} could not stop: {failed}");
            }
        }

        if (_session is { } session)
        {
            _world.Sessions.End(session);
        }

        // Every document's class told it is hidden, and every document taken away: the editor
        // shows each again as a preview, afresh.
        _world.Ui.End(despawn: true);

        // The settings the game shared saved where they changed, and let go of with its classes.
        _world.Preferences.LetGo();
    }

    private void Start(string name, Func<Flow, Task> body)
    {
        var flow = new Flow(_world, Session, name);
        Session.Run(() => body(flow), $"the flow {name}");
    }
}
