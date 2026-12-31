using System.Collections.Concurrent;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What a system body receives when it runs: a <c>ref struct</c>, as its <see cref="Chunks"/>' pointers last only for the call.</summary>
public readonly unsafe ref struct SystemContext
{
    private readonly nint* _resources;
    private readonly int _resourceCount;
    private readonly CommandBuffer? _commands;
    private readonly Gizmos? _gizmos;

    /// <summary>Whether this is a slice's, inside <see cref="ForEachChunkParallel"/>.</summary>
    private readonly bool _parallel;

    internal SystemContext(
        ChunkCollection chunks,
        float deltaTime,
        long frame,
        nint* resources,
        int resourceCount,
        CommandBuffer commands,
        Gizmos gizmos,
        EditorSelection selection)
    {
        Chunks = chunks;
        DeltaTime = deltaTime;
        Frame = frame;
        _resources = resources;
        _resourceCount = resourceCount;
        _commands = commands;
        _gizmos = gizmos;
        Selection = selection;
    }

    /// <summary>A slice's context, inside <see cref="ForEachChunkParallel"/>: no commands, gizmos or world.</summary>
    internal SystemContext(
        ChunkCollection chunks,
        float deltaTime,
        long frame,
        nint* resources,
        int resourceCount,
        EditorSelection selection)
    {
        Chunks = chunks;
        DeltaTime = deltaTime;
        Frame = frame;
        _resources = resources;
        _resourceCount = resourceCount;
        Selection = selection;
        _parallel = true;
    }

    /// <summary>
    /// Records entities to create or remove, applied after the frame, as spawning now would invalidate the
    /// spans this system iterates. Each system's own, so recording needs no locking. Not inside
    /// <see cref="ForEachChunkParallel"/>: record after it.
    /// </summary>
    public CommandBuffer Commands => _parallel ? throw ParallelBody.Refusal("context.Commands") : _commands!;

    /// <summary>
    /// The world's assets, to load, make, copy, change and let go of while the system runs, at once, as an
    /// asset is in no table a chunk points into: a copy's id is there on the next line, and giving it to an
    /// entity is a command. Safe from systems running in parallel, under the world's asset lock.
    /// </summary>
    /// <remarks>
    /// <code>
    /// MaterialId mine = context.Assets.CopyMaterial(context.Assets.MaterialOf(entity)!.Value);
    /// context.Assets.UpdateMaterial(mine, MaterialSpec.Colored(new Color(1f, 0.2f, 0.2f)));
    /// context.Commands.SetMaterial(entity, mine);
    /// context.Assets.Release(mine);   // the entity keeps it, and it goes when the entity does
    /// </code>
    /// </remarks>
    public AssetAccess Assets => new(WorldFor("context.Assets"));

    /// <summary>
    /// The world's scenes, to load and unload a slice at a time while the game plays (<see cref="SceneAccess"/>):
    /// asked now and done between frames, so safe from systems running in parallel.
    /// </summary>
    public SceneAccess Scenes => new(WorldFor("context.Scenes"));

    /// <summary>The objects the game keeps that are no data of the ECS's, by their type; see <see cref="Abyss.Core.Services"/>.</summary>
    public Services Services => WorldFor("context.Services").Services;

    /// <summary>
    /// Player zero's input actions this frame: <c>context.Input.Pressed("Jump")</c>, <c>context.Input.Vector("Move")</c>
    /// (<see cref="PlayerInput"/>), read once a frame, so the same for every system and safe in parallel. Not
    /// inside <see cref="ForEachChunkParallel"/>: ask before it.
    /// </summary>
    public PlayerInput Input => WorldFor("context.Input").Input;

    /// <summary>
    /// The game's network: what players sent the server, <c>context.Network.Server.Received&lt;Chat&gt;()</c>, what the server
    /// sent this player, and what to send (<see cref="GameNetwork"/>). Not in a parallel system, as what a system sends is
    /// the frame's: send from one that is not.
    /// </summary>
    public GameNetwork Network => WorldFor("context.Network").Network;

    /// <summary>A player's input actions, to ask about this frame; see <see cref="Input"/>.</summary>
    /// <param name="player">Which player, from zero.</param>
    public PlayerInput InputOf(int player) => WorldFor("context.InputOf").InputOf(player);

    /// <summary>
    /// The game's strings in the player's language, and its languages:
    /// <c>context.Localization.Text(Strings.Hud.Coins(coins))</c> (<see cref="Abyss.Core.Localization"/>).
    /// Safe in parallel; not inside <see cref="ForEachChunkParallel"/>: ask before it.
    /// </summary>
    public Localization Localization => WorldFor("context.Localization").Localization;

    /// <summary>
    /// What this system draws lines with over the editor's Scene panel; see
    /// <see cref="Abyss.Core.Gizmos"/>. Its own, as <see cref="Commands"/> is, and kept only in the
    /// editor: in a game on its own every call returns at once. Not inside
    /// <see cref="ForEachChunkParallel"/>: draw after it.
    /// </summary>
    public Gizmos Gizmos => _parallel ? throw ParallelBody.Refusal("context.Gizmos") : _gizmos!;

    /// <summary>
    /// What the editor has picked, for drawing more for it; empty in a game on its own. See
    /// <see cref="EditorSelection"/>.
    /// </summary>
    public EditorSelection Selection { get; }

    /// <summary>
    /// The chunks matching this system's query, already resolved; inside
    /// <see cref="ForEachChunkParallel"/>, the slice alone.
    /// </summary>
    public ChunkCollection Chunks { get; }

    /// <summary>
    /// The events of type <typeparamref name="T"/> clips fired on the last frame, in order, each its struct as the
    /// clip's timeline set it (<see cref="World.FiredEvents{T}"/>); read once a frame, so safe in parallel.
    /// </summary>
    /// <typeparam name="T">The event's struct, marked <see cref="AnimationEventAttribute"/>.</typeparam>
    public IReadOnlyList<Fired<T>> Events<T>()
        where T : unmanaged => WorldFor("context.Events").FiredEvents<T>();

    /// <summary>
    /// Another entity's component <typeparamref name="T"/>, read at once: <c>false</c> where the entity is gone
    /// or carries none (<see cref="World.TryRead{T}"/>). Not inside <see cref="ForEachChunkParallel"/>.
    /// </summary>
    /// <remarks>
    /// <code>
    /// if (context.TryRead(turret.Target.Entity, out GlobalTransform target)) { ... }
    /// </code>
    /// </remarks>
    public bool TryRead<T>(ulong entity, out T value)
        where T : unmanaged => WorldFor("context.TryRead").TryRead(entity, out value);

    /// <summary>
    /// Writes another entity's component <typeparamref name="T"/> at once, which later systems see as changed:
    /// <c>false</c> where the entity is gone or carries none (<see cref="World.Write{T}"/>). Not inside
    /// <see cref="ForEachChunkParallel"/>.
    /// </summary>
    public bool Write<T>(ulong entity, in T value)
        where T : unmanaged => WorldFor("context.Write").Write(entity, in value);

    /// <summary>
    /// A text holding <paramref name="text"/>, for a <see cref="SharedText"/> field:
    /// <c>label.Caption = context.Text($"Score {score}")</c> (<see cref="World.Text(string?)"/>). Safe in parallel, under
    /// the text store's lock; not inside <see cref="ForEachChunkParallel"/>.
    /// </summary>
    public SharedText Text(string? text) => WorldFor("context.Text").Text(text);

    /// <summary>
    /// A text an interpolated string writes, <c>context.Text($"Score {score}")</c>, with no string made, nor
    /// anything else (<see cref="World.Text(ref SharedTextHandler)"/>); refused where <see cref="Text(string?)"/> is.
    /// </summary>
    public SharedText Text(ref SharedTextHandler text) => WorldFor("context.Text").Text(ref text);

    /// <summary>A text holding <paramref name="text"/>, from a buffer of the caller's (<see cref="World.Text(ReadOnlySpan{char})"/>); refused where <see cref="Text(string?)"/> is.</summary>
    public SharedText Text(scoped ReadOnlySpan<char> text) => WorldFor("context.Text").Text(text);

    /// <summary>The string a text holds; see <see cref="World.TextOf"/>, and <see cref="Text(string?)"/> for where it is refused.</summary>
    public string TextOf(SharedText text) => WorldFor("context.TextOf").TextOf(text);

    /// <summary>Seconds since the previous frame.</summary>
    public float DeltaTime { get; }

    /// <summary>Monotonic frame counter, starting at zero.</summary>
    public long Frame { get; }

    /// <summary>Number of resources this system declared.</summary>
    public int ResourceCount => _resourceCount;

    /// <summary>Read-only access to a declared resource, by the index it was declared at; fetched once for the run, so free here.</summary>
    public Res<T> Resource<T>(int index)
        where T : unmanaged
        => new((byte*)ResourcePointer(index));

    /// <summary>Read/write access to a declared resource, by declaration index.</summary>
    /// <remarks>Not inside <see cref="ForEachChunkParallel"/>, where slices would write it at once.</remarks>
    public ResMut<T> ResourceMut<T>(int index)
        where T : unmanaged
        => _parallel ? throw ParallelBody.Refusal("context.ResourceMut") : new((byte*)ResourcePointer(index));

    /// <summary>
    /// Runs <paramref name="body"/> over this system's chunks a slice at a time, across the machine's cores, and
    /// returns when every one has run: for a loop over many entities that each stand alone.
    /// </summary>
    /// <remarks>
    /// <code>
    /// schedule.Add("Wobble", [transform.Write(), wobble.Write()], static context =>
    ///     context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
    ///     {
    ///         Span&lt;Transform&gt; transforms = chunk.GetSpan&lt;Transform&gt;(0);
    ///         Span&lt;Wobble&gt; wobbles = chunk.GetSpan&lt;Wobble&gt;(1);
    ///         for (int i = 0; i &lt; transforms.Length; i++)
    ///         {
    ///             ref Wobble bob = ref wobbles[i];
    ///             bob.Phase += bob.Speed * slice.DeltaTime;
    ///             transforms[i].TranslationY = bob.Height * MathF.Sin(bob.Phase);
    ///         }
    ///     }));
    /// </code>
    /// <para>
    /// A slice is part of one chunk, its spans starting at its first row. It has its chunk,
    /// <see cref="DeltaTime"/>, <see cref="Frame"/>, <see cref="Resource{T}"/> and <see cref="Selection"/>;
    /// anything that changes the world or belongs to the whole system is refused (<see cref="Commands"/>,
    /// <see cref="Gizmos"/>, <see cref="ResourceMut{T}"/>, <see cref="Assets"/>, <see cref="Scenes"/>,
    /// <see cref="Services"/>, <see cref="Events{T}"/>, <see cref="Input"/>, any world call), even with a single
    /// slice, so a small test catches what a large game would. The result equals a single thread's as long as
    /// each slice writes only its own rows; a slice that throws skips the slices not yet started and is
    /// rethrown here. It stops allocating after a frame or two.
    /// </para>
    /// </remarks>
    /// <param name="body">What runs for each slice. A <c>static</c> lambda, so nothing is allocated for it.</param>
    /// <param name="minimumSlice">The fewest rows a slice is given: more for a loop whose rows cost little.</param>
    /// <exception cref="InvalidOperationException">Called inside another <see cref="ForEachChunkParallel"/>.</exception>
    public void ForEachChunkParallel(ParallelChunkBody body, int minimumSlice = 1024)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentOutOfRangeException.ThrowIfLessThan(minimumSlice, 1);
        if (_parallel)
        {
            throw ParallelBody.Refusal(nameof(ForEachChunkParallel));
        }

        ParallelSlices.Run(Chunks, minimumSlice, DeltaTime, Frame, _resources, _resourceCount, Selection, body);
    }

    /// <summary>The world, for <paramref name="what"/>; refused inside <see cref="ForEachChunkParallel"/>.</summary>
    private World WorldFor(string what) => _parallel ? throw ParallelBody.Refusal(what) : _commands!.World;

    private nint ResourcePointer(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _resourceCount);
        return _resources[index];
    }
}

/// <summary>The body of a system: a <c>static</c> lambda or method group, so the schedule allocates nothing per frame.</summary>
public delegate void SystemBody(SystemContext context);

/// <summary>An ordered set of systems that the engine can run, sequentially or in parallel.</summary>
/// <remarks>
/// Systems that do not conflict may overlap; those that do are ordered by registration index, so a
/// parallel run gives exactly the sequential result. Borrows are taken and released around each run. A
/// system that throws is reported (<see cref="SystemFailed"/>) and the rest run: one bad script does not
/// freeze the game, and neither path skips systems.
/// </remarks>
public sealed partial class Schedule : IDisposable
{
    /// <summary>The source a failure is written to the <see cref="Log"/> under, when nothing handles it.</summary>
    public const string LogSource = "schedule";

    private readonly World _world;
    private readonly List<ScheduledSystem> _systems = [];

    /// <summary>
    /// Serializes entry into the native library: resolving and releasing queries, as the native world and its
    /// borrow ledger are not thread-safe. Bodies, the real work, run outside it, as the conflict graph keeps
    /// concurrent systems off each other's columns.
    /// </summary>
    private readonly Lock _native = new();

    /// <summary>
    /// Serializes failure reporting, so two failures' output cannot interleave; apart from <see cref="_native"/>
    /// so a slow handler holds up no resolve.
    /// </summary>
    private readonly Lock _reporting = new();

    private readonly HashSet<(int From, int To)> _explicitEdges = [];

    /// <summary>Indices of systems nothing may overlap: hosted Bevy systems, which take the world (<see cref="AddHosted"/>).</summary>
    private readonly HashSet<int> _barriers = [];

    /// <summary>
    /// A topological order of the systems, which sequential runs follow: not registration order, as
    /// <see cref="RunBefore"/> can put a later system first and a parallel run would honor it.
    /// </summary>
    private int[] _order = [];
    private int[][] _successors = [];
    private int[] _initialPending = [];
    private int[] _pending = [];
    private ParallelExecutor? _executor;
    private bool _built;
    private long _frame;
    private bool _drawsGizmos;
    private Schedule? _fixed;
    private Schedule? _input;

    /// <summary>The schedule whose fixed or input systems this is; null for any other.</summary>
    private readonly Schedule? _phaseOf;

    /// <summary>Whether this is a schedule's input systems rather than its fixed ones.</summary>
    private readonly bool _isInput;

    /// <summary>Whether any of its systems is predicted (<see cref="Predict"/>), so a replay has something to run.</summary>
    private bool _predicts;

    /// <summary>The plugin being built into this schedule, which each system added is kept as being of; see <see cref="AddPlugin"/>.</summary>
    private Type? _building;

    /// <summary>
    /// What is told how long each system took as it ran and what it allocated, for a profiler; nothing
    /// is measured while it is null, as it is unless something sets it. Its <see cref="Fixed"/>
    /// systems are told to this schedule's.
    /// </summary>
    public ISystemTimings? Timings { get; set; }

    /// <summary>Creates an empty schedule over <paramref name="world"/>.</summary>
    public Schedule(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        _world = world;
    }

    /// <summary>The fixed systems of <paramref name="of"/>, or its input systems, drawing as it does.</summary>
    private Schedule(World world, Schedule of, bool input)
        : this(world)
    {
        _phaseOf = of;
        _isInput = input;
        _drawsGizmos = of._drawsGizmos;
    }

    /// <summary>The world this schedule runs against.</summary>
    public World World => _world;

    /// <summary>
    /// The systems that run at the game's fixed rate rather than once a frame: a schedule of their own over
    /// the same world, run once for each step of the fixed clock with the step as their
    /// <see cref="SystemContext.DeltaTime"/>, a sixtieth of a second unless the project's Time settings say
    /// otherwise, before the frame's systems. For what must move the same at any frame rate: physics.
    /// </summary>
    /// <remarks>
    /// A system goes in with <c>schedule.Fixed.Add(...)</c> or <see cref="AbyssSystemAttribute.Fixed"/>, ordered
    /// among its own and never overlapping the frame's. Run by <see cref="RunFixed"/>, after the <see cref="Input"/>
    /// systems; held while paused.
    /// </remarks>
    public Schedule Fixed => _phaseOf is null ? _fixed ??= new Schedule(_world, this, input: false) : _isInput ? _phaseOf.Fixed : this;

    /// <summary>
    /// The systems that set the players' controls for each fixed step (<see cref="GameNetwork.SetInput{T}"/>): a
    /// schedule of their own, run at the start of each step before the <see cref="Fixed"/> systems, which read what they
    /// set from the entities the player controls.
    /// </summary>
    /// <remarks>
    /// A system goes in with <c>schedule.Input.Add(...)</c> or <see cref="AbyssSystemAttribute.Input"/>. It reads the
    /// devices as a fixed system does, what happened since the step before; see <see cref="NetInputAttribute"/>.
    /// </remarks>
    public Schedule Input => _phaseOf is null ? _input ??= new Schedule(_world, this, input: true) : _isInput ? this : _phaseOf.Input;

    /// <summary>Whether this is a schedule's <see cref="Fixed"/> or <see cref="Input"/> systems: what runs once a fixed step.</summary>
    public bool IsFixed => _phaseOf is not null;

    /// <summary>Whether this is a schedule's <see cref="Input"/> systems.</summary>
    public bool IsInput => _isInput;

    /// <summary>
    /// Runs one step of <paramref name="step"/> seconds: the <see cref="Input"/> systems, then the inputs they set
    /// written into the entities this player controls, then the <see cref="Fixed"/> systems. What a game's fixed clock
    /// does once for each step. Nothing until this schedule has run its first frame, so a game's fixed systems never run
    /// before its first frame's.
    /// </summary>
    /// <param name="step">Seconds of the step: the project's Fixed Timestep.</param>
    public void RunFixed(float step) => RunStep(step, this);

    /// <summary>
    /// Runs one step of <paramref name="step"/> seconds of several schedules over one world, as an editor runs its own
    /// beside a game's: every one's <see cref="Input"/> systems, then the inputs they set written into the entities this
    /// player controls, then every one's <see cref="Fixed"/> systems, each as <see cref="RunFixed"/> runs them.
    /// </summary>
    /// <param name="step">Seconds of the step: the project's Fixed Timestep.</param>
    /// <param name="schedules">The schedules, in the order they run; null ones are passed over.</param>
    /// <exception cref="ArgumentException">Two of them run over different worlds.</exception>
    public static void RunStep(float step, params ReadOnlySpan<Schedule?> schedules)
    {
        World? world = null;
        bool runs = false;
        foreach (Schedule? schedule in schedules)
        {
            if (schedule is null)
            {
                continue;
            }

            ObjectDisposedException.ThrowIf(schedule._disposed, schedule);
            if (world is not null && schedule._world != world)
            {
                throw new ArgumentException("The schedules of one step run over one world.", nameof(schedules));
            }

            world = schedule._world;
            runs |= schedule.InputPhase is not null || schedule.FixedPhase is not null;
        }

        if (world is null || !runs)
        {
            return;
        }

        // Inside a step the world's clock says so, as the engine's does: here where the engine is not
        // what runs the step - a world of no frame loop's, a test's.
        bool marked = world.Time.BeginUnclockedStep(step);
        if (marked)
        {
            world.TakesFixedSteps = true;
            world.BeginInputStep();
            world.NetworkIfAny?.BeginStep();
        }

        try
        {
            Replay(world, step, schedules);
            world.InInputPhase = true;
            try
            {
                foreach (Schedule? schedule in schedules)
                {
                    schedule?.InputPhase?.Run(step);
                }
            }
            finally
            {
                world.InInputPhase = false;
            }

            world.CommitInputs();
            foreach (Schedule? schedule in schedules)
            {
                schedule?.FixedPhase?.Run(step);
            }

            world.NetworkIfAny?.StepTaken();
        }
        finally
        {
            if (marked)
            {
                world.NetworkIfAny?.EndStep();
                world.Time.EndStep();
            }
        }
    }

    /// <summary>
    /// Begins a step on the network, before its input systems: on a player with a correction due, the copies it predicts
    /// are put where the server has them, and the predicted systems of <paramref name="schedules"/> run again for each
    /// step taken since, with that step's inputs and time. See <see cref="NetMovement.Predicted"/>.
    /// </summary>
    private static void Replay(World world, float step, ReadOnlySpan<Schedule?> schedules)
    {
        if (world.NetworkIfAny is not { } network)
        {
            return;
        }

        (long first, long count) = network.StepBegin();
        if (count == 0)
        {
            return;
        }

        try
        {
            for (long replayed = first; replayed < first + count; replayed++)
            {
                network.BeginReplayStep(replayed);
                foreach (Schedule? schedule in schedules)
                {
                    schedule?.FixedPhase?.RunPredicted(step);
                }

                network.StepTaken();
            }
        }
        finally
        {
            network.EndReplay();
        }
    }

    /// <summary>The input systems a step runs of this schedule: its own where it is them, its <see cref="Input"/> once it has run a frame.</summary>
    private Schedule? InputPhase => _phaseOf is not null ? (_isInput ? this : null) : _input is { Count: > 0 } && _frame > 0 ? _input : null;

    /// <summary>The fixed systems a step runs of this schedule: its own where it is them, its <see cref="Fixed"/> once it has run a frame.</summary>
    private Schedule? FixedPhase => _phaseOf is not null ? (_isInput ? null : this) : _fixed is { Count: > 0 } && _frame > 0 ? _fixed : null;

    /// <summary>Number of systems in the schedule.</summary>
    public int Count => _systems.Count;

    /// <summary>Frames run so far.</summary>
    public long Frame => _frame;

    /// <summary>
    /// Whether what its systems draw with their <see cref="SystemContext.Gizmos"/> is kept, for the
    /// editor to draw over its Scene panel: set for the schedules the editor runs. Off, as it is in a
    /// game on its own, every call to draw returns at once and nothing is kept.
    /// </summary>
    public bool DrawsGizmos
    {
        get => _drawsGizmos;
        set
        {
            _drawsGizmos = value;
            if (_fixed is not null)
            {
                _fixed.DrawsGizmos = value;
            }

            if (_input is not null)
            {
                _input.DrawsGizmos = value;
            }

            if (!value)
            {
                foreach (ScheduledSystem system in _systems)
                {
                    system.Gizmos.Lines.Clear();
                }
            }
        }
    }

    /// <summary>
    /// Adds the lines each system drew with its gizmos when it last ran to <paramref name="into"/>,
    /// system by system in the order they were added: what was drawn before a pause, while the
    /// schedule is not run.
    /// </summary>
    /// <returns>How many lines were added.</returns>
    public int Drawn(List<GizmoSegment> into)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(into);

        int before = into.Count;
        foreach (ScheduledSystem system in _systems)
        {
            into.AddRange(system.Gizmos.Lines);
        }

        // What the input and fixed systems drew in their last step.
        _input?.Drawn(into);
        _fixed?.Drawn(into);
        return into.Count - before;
    }

    /// <summary>
    /// The longest chain of systems that must run one after another: the fewest sequential steps a frame
    /// needs on any number of cores. Available after the plan is built.
    /// </summary>
    public int CriticalPathLength { get; private set; }

    /// <summary>Called when a system throws. Set it to route failures into the host's logging.</summary>
    /// <remarks>
    /// Unset, failures go to <see cref="Log"/> as errors from <c>schedule</c>, the editor's Logs panel. Called
    /// under a lock, so it need not be thread-safe; an exception it throws propagates.
    /// </remarks>
    public SystemErrorHandler? SystemFailed { get; set; }

    /// <summary>Total system failures observed since the schedule was created.</summary>
    public long FailureCount { get; private set; }

    /// <summary>Adds a system.</summary>
    /// <param name="name">Display name, used in diagnostics.</param>
    /// <param name="terms">The components the system reads and writes.</param>
    /// <param name="body">What the system does.</param>
    /// <param name="markChanged">
    /// Whether to bump Bevy's change ticks for this system's write columns after it runs, a write per
    /// entity per column. Unset, on when it writes a component with a Rust type, which Rust may be
    /// watching (an unpublished <see cref="Transform"/> write never moves the entity), off otherwise.
    /// </param>
    /// <param name="structural">
    /// What the system may change about the shape of the world - which archetypes it may spawn,
    /// add or remove, and whether it may despawn or reparent. Defaults to
    /// <see cref="StructuralAccess.None"/>: a system that declares nothing may record nothing.
    /// </param>
    public SystemId Add(
        string name,
        ReadOnlySpan<QueryTerm> terms,
        SystemBody body,
        bool? markChanged = null,
        StructuralAccess structural = default)
        => Add(name, terms, default, default, body, markChanged, structural);

    /// <summary>
    /// Adds a system whose query is narrowed by presence filters. No <c>(terms, resources, body)</c> overload,
    /// which would make an empty collection ambiguous: pass <c>default</c> for filters.
    /// </summary>
    public SystemId Add(
        string name,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters,
        SystemBody body,
        bool? markChanged = null,
        StructuralAccess structural = default)
        => Add(name, terms, filters, default, body, markChanged, structural);

    /// <summary>
    /// Adds a system declaring components, filters and resources; filters let two writers of a component run
    /// in parallel rather than one after the other.
    /// </summary>
    public SystemId Add(
        string name,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters,
        ReadOnlySpan<ResourceTerm> resources,
        SystemBody body,
        bool? markChanged = null,
        StructuralAccess structural = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        ObjectDisposedException.ThrowIf(_disposed, this);

        // An input system writes the step's inputs, which it may touch alone: reading the devices and
        // setting them. Every one writing them runs one after another, in the order they were added.
        if (_isInput)
        {
            resources = (ResourceTerm[])[.. resources, _world.WritesStepInputs()];
        }

        SystemId id = _world.RegisterSystem(name, terms, filters, resources);

        // A system touching no component, with resources or none, has no entities to iterate, so it has no
        // query. The body still runs once per frame, with an empty chunk collection.
        Query? query = terms.IsEmpty ? null : _world.CreateQuery(terms, filters);

        // Kept as native terms rather than ids because the same array is what takes and gives
        // back the run's resource borrows, and a borrow has to know whether it is shared.
        var resourceTerms = new NativeResourceTerm[resources.Length];
        for (int i = 0; i < resources.Length; i++)
        {
            resourceTerms[i] = resources[i].ToNative();
        }

        _systems.Add(new ScheduledSystem(
            id,
            name,
            query,
            body,
            markChanged ?? WritesARustComponent(terms),
            resourceTerms,
            new CommandBuffer(_world, name, structural),
            (_phaseOf ?? this)._building));
        _built = false;

        return id;
    }

    /// <summary>
    /// Whether any write term names a component with a Rust type, the engine's, Bevy's or a plugin's: what
    /// decides <c>markChanged</c> left unset, as Rust may watch any of those through change ticks.
    /// </summary>
    private bool WritesARustComponent(ReadOnlySpan<QueryTerm> terms)
    {
        foreach (QueryTerm term in terms)
        {
            if (term.Access == ComponentAccess.Write
                && (_world.TraitsOf(term.Component) & ComponentTraits.Rust) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Adds a system whose body is native engine code rather than a C# delegate.</summary>
    /// <remarks>
    /// An ordinary member of the schedule, judged by the same conflict analysis. Its terms must be exactly
    /// the columns the body expects, checked here, as a chunk carries no element sizes. It records no
    /// commands: it has no world handle, which lets it run outside the native lock.
    /// </remarks>
    /// <param name="name">Display name, used in diagnostics.</param>
    /// <param name="body">The native body to run.</param>
    /// <param name="terms">The components it reads and writes, matching the body's columns.</param>
    /// <param name="filters">Presence constraints narrowing which entities it applies to.</param>
    /// <param name="markChanged">See <see cref="Add(string, ReadOnlySpan{QueryTerm}, SystemBody, bool?, StructuralAccess)"/>.</param>
    /// <exception cref="ArgumentException">The terms are not the columns the body expects.</exception>
    public unsafe SystemId AddNative(
        string name,
        NativeBody body,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters = default,
        bool? markChanged = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        body.ValidateTerms(terms, nameof(terms));

        // One closure per system, created here rather than per frame. The chunk pointer travels
        // back across the boundary inside the same call that received it, which is exactly how
        // long it is valid for.
        SystemBody forward = context => AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_native_body_run(
                body.Value,
                context.Chunks.Pointer,
                (uint)context.Chunks.Length,
                context.DeltaTime,
                (ulong)context.Frame));

        return Add(name, terms, filters, default, forward, markChanged);
    }

    /// <summary>Adds a system the engine runs itself, such as transform propagation.</summary>
    /// <remarks>
    /// A real <c>bevy_ecs</c> system needing the whole world, as a child's transform depends on its parent's in
    /// another table. A barrier: it takes <c>&amp;mut World</c>, so nothing overlaps it; it still declares access,
    /// so a C# system writing <see cref="Transform"/> is ordered against it.
    /// </remarks>
    /// <param name="name">The name the engine registered the system under.</param>
    /// <exception cref="AbyssException">No system is registered under that name.</exception>
    public unsafe SystemId AddHosted(string name)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrEmpty(name);

        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_lookup(_world.Handle, name, &found));

        // Copied out of the address-taken local, which a lambda may not capture.
        uint id = found;

        // The barrier edges added in Build make this safe; the lock only stops a resolve starting while
        // the world is being changed.
        SystemBody forward = _ =>
        {
            lock (_native)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_system_run(_world.Handle, id));
                _world.RefreshVersion();
            }
        };

        _systems.Add(new ScheduledSystem(
            new SystemId(id),
            name,
            query: null,
            forward,
            markChanged: false,
            resourceTerms: [],
            new CommandBuffer(_world, name, StructuralAccess.None),
            (_phaseOf ?? this)._building));

        _barriers.Add(_systems.Count - 1);
        _built = false;

        return new SystemId(id);
    }

    /// <summary>
    /// Requires <paramref name="earlier"/> to finish before <paramref name="later"/> starts: what conflict analysis
    /// cannot say, such as input read before movement. For a pair that conflicts, it overrides registration
    /// order.
    /// </summary>
    public void RunBefore(SystemId earlier, SystemId later)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int from = RequireIndex(earlier, nameof(earlier));
        int to = RequireIndex(later, nameof(later));

        if (from == to)
        {
            throw new ArgumentException("A system cannot be ordered against itself.", nameof(later));
        }

        _explicitEdges.Add((from, to));
        _built = false;
    }

    /// <summary>Requires <paramref name="later"/> to start only after <paramref name="earlier"/> finishes: <see cref="RunBefore"/>, mirrored.</summary>
    public void RunAfter(SystemId later, SystemId earlier) => RunBefore(earlier, later);

    /// <summary>
    /// Makes <paramref name="system"/> run alone: every system added before it finishes before it starts, and every
    /// one added after starts after it, whatever they touch, in the order added over any <see cref="RunBefore"/>.
    /// For a physics step, whose contacts every later system sees, as Bevy's exclusive systems are.
    /// </summary>
    public void RunAlone(SystemId system)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _barriers.Add(RequireIndex(system, nameof(system)));
        _built = false;
    }

    /// <summary>
    /// Makes <paramref name="system"/>, one of these <see cref="Fixed"/> systems, a predicted one, as
    /// <see cref="AbyssSystemAttribute.Predicted"/> does: on a player's machine it sees only the copies that player predicts
    /// (<see cref="NetMovement.Predicted"/>), and runs again over the steps since each time the server's state of a step
    /// comes back different.
    /// </summary>
    /// <exception cref="InvalidOperationException">These are not a schedule's <see cref="Fixed"/> systems.</exception>
    public void Predict(SystemId system)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_phaseOf is null || _isInput)
        {
            throw new InvalidOperationException(
                "Only a fixed system is predicted: add it with schedule.Fixed.Add, then call schedule.Fixed.Predict.");
        }

        ScheduledSystem scheduled = _systems[RequireIndex(system, nameof(system))];
        scheduled.Predicted = true;
        scheduled.Query?.SetPredicted(true);
        _predicts = true;
    }

    /// <summary>
    /// Computes the execution plan from the conflict graph and any explicit ordering; the first run after a
    /// change does it, so call it to pay the cost, read <see cref="CriticalPathLength"/>, or find a cycle early.
    /// </summary>
    /// <exception cref="InvalidOperationException">The ordering constraints form a cycle.</exception>
    public void Build()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        int count = _systems.Count;
        var edges = new HashSet<(int From, int To)>(_explicitEdges);

        // Built once, as the conflict list is O(n^2) in systems and a linear lookup inside it O(n^3).
        var indices = new Dictionary<SystemId, int>(count);
        for (int i = 0; i < count; i++)
        {
            indices[_systems[i].Id] = i;
        }

        // A conflict says two systems must not overlap, not which goes first: registration order makes the
        // plan a DAG and a parallel run the sequential result. An explicit constraint on the pair wins.
        foreach (SystemConflict conflict in _world.ComputeSystemConflicts())
        {
            // Conflicts can name systems registered outside this schedule, which is why a miss is
            // skipped rather than treated as impossible.
            if (!indices.TryGetValue(conflict.First, out int first) ||
                !indices.TryGetValue(conflict.Second, out int second))
            {
                continue;
            }

            if (first > second)
            {
                (first, second) = (second, first);
            }

            if (!edges.Contains((second, first)))
            {
                edges.Add((first, second));
            }
        }

        // A barrier is ordered against every other system, not just the ones it conflicts with:
        // running it takes the world exclusively, which no access declaration can express.
        foreach (int barrier in _barriers)
        {
            for (int other = 0; other < count; other++)
            {
                if (other == barrier)
                {
                    continue;
                }

                edges.Remove(other < barrier ? (barrier, other) : (other, barrier));
                edges.Add(other < barrier ? (other, barrier) : (barrier, other));
            }
        }

        var successors = new List<int>[count];
        _initialPending = new int[count];

        for (int i = 0; i < count; i++)
        {
            successors[i] = [];
        }

        foreach ((int from, int to) in edges)
        {
            successors[from].Add(to);
            _initialPending[to]++;
        }

        _successors = new int[count][];
        for (int i = 0; i < count; i++)
        {
            _successors[i] = [.. successors[i]];
        }

        _order = BuildTopologicalOrder();

        _pending = new int[count];
        CriticalPathLength = ComputeCriticalPath(_order);
        _built = true;
    }

    /// <summary>
    /// Rejects a plan whose constraints cannot be satisfied, naming the systems: explicit constraints can form
    /// a cycle, which would leave part of the schedule never run.
    /// </summary>
    private int[] BuildTopologicalOrder()
    {
        int count = _systems.Count;
        var pending = (int[])_initialPending.Clone();

        // Lowest index first among the equally ready, so a schedule with no constraints runs in
        // registration order.
        var ready = new PriorityQueue<int, int>();

        for (int i = 0; i < count; i++)
        {
            if (pending[i] == 0)
            {
                ready.Enqueue(i, i);
            }
        }

        var order = new List<int>(count);
        while (ready.TryDequeue(out int index, out _))
        {
            order.Add(index);
            foreach (int next in _successors[index])
            {
                if (--pending[next] == 0)
                {
                    ready.Enqueue(next, next);
                }
            }
        }

        if (order.Count == count)
        {
            return [.. order];
        }

        IEnumerable<string> stuck = Enumerable
            .Range(0, count)
            .Where(i => pending[i] > 0)
            .Select(i => _systems[i].Name);

        throw new InvalidOperationException(
            "The schedule's ordering constraints form a cycle, so no execution order satisfies " +
            $"them. Systems involved: {string.Join(", ", stuck)}. Check for an explicit ordering " +
            "that contradicts another, or one that reverses a pair the conflict analysis already " +
            "orders.");
    }

    /// <summary>Runs every system once, in registration order, on the calling thread.</summary>
    public void Run(float deltaTime)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureBuilt();

        long frame = _frame;
        foreach (int index in _order)
        {
            RunSystem(_systems[index], deltaTime, frame);
        }

        ApplyCommands();
        _frame++;
    }

    /// <summary>
    /// Runs the predicted systems again for a step a replay takes, in order on the calling thread, with what they recorded
    /// applied after: a step already counted, not counted again.
    /// </summary>
    private void RunPredicted(float deltaTime)
    {
        if (!_predicts)
        {
            return;
        }

        EnsureBuilt();
        foreach (int index in _order)
        {
            ScheduledSystem system = _systems[index];
            if (system.Predicted)
            {
                RunSystem(system, deltaTime, _frame);
            }
        }

        ApplyCommands();
    }

    /// <summary>
    /// Runs every system once, overlapping those that do not conflict: the same result as <see cref="Run"/>.
    /// </summary>
    /// <param name="deltaTime">Seconds since the previous frame.</param>
    /// <param name="maxDegreeOfParallelism">
    /// Worker threads to use, or <c>0</c> for <see cref="Environment.ProcessorCount"/>.
    /// </param>
    public void RunParallel(float deltaTime, int maxDegreeOfParallelism = 0)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        EnsureBuilt();

        if (_systems.Count <= 1)
        {
            Run(deltaTime);
            return;
        }

        int workers = maxDegreeOfParallelism > 0
            ? maxDegreeOfParallelism
            : Environment.ProcessorCount;

        // One thread, a browser's among them (see Browser): the systems in turn on this one, with no
        // worker started to run them on.
        if (workers <= 1 || Browser.IsHost)
        {
            Run(deltaTime);
            return;
        }

        workers = Math.Clamp(workers, 1, _systems.Count);

        _executor ??= new ParallelExecutor(this);
        _executor.Run(deltaTime, _frame, workers);

        ApplyCommands();
        _frame++;
    }

    /// <summary>
    /// Applies every system's recorded commands, after all have run, when no chunk pointer is out, in the
    /// schedule's order, not the workers' finishing order, so a parallel frame spawns what a sequential one
    /// would. A buffer that fails is reported as a system failure and the rest still run.
    /// </summary>
    private void ApplyCommands()
    {
        ISystemTimings? timings = (_phaseOf ?? this).Timings;
        long started = timings is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        long allocated = timings is null ? 0 : GC.GetAllocatedBytesForCurrentThread() - HostProfile.OwnBytes;
        bool applied = false;

        foreach (int index in _order)
        {
            ScheduledSystem system = _systems[index];
            if (system.Commands.IsEmpty)
            {
                continue;
            }

            applied = true;
            try
            {
                system.Commands.Apply();
            }
            catch (Exception error)
            {
                Report(system, error, _frame, executed: true);
            }
        }

        // Told only where there were any, so a frame of no commands lists none.
        if (applied)
        {
            timings?.Ran(new SystemTiming(
                SystemTiming.CommandsApplied,
                null,
                IsFixed,
                System.Diagnostics.Stopwatch.GetTimestamp() - started,
                GC.GetAllocatedBytesForCurrentThread() - HostProfile.OwnBytes - allocated));
        }
    }

    /// <summary>Releases every query the schedule owns.</summary>
    public void Dispose()
    {
        // Its world's loop runs on a page's frames, which go on running it; see World.LoopOnPage.
        if (_disposed || _world.LoopOnPage)
        {
            return;
        }

        _disposed = true;

        // A game's code stops with its schedule, if nothing stopped it before; its fixed and input
        // systems are the schedule's, and stop with it.
        if (_phaseOf is null)
        {
            Stop();
        }

        ForgetAddedInEditor();
        ForgetNotedInEditor();
        ForgetBakers();
        ForgetImporters();
        ForgetEditInScene();
        ForgetMenuItems();
        ForgetEditorWindows();
        ForgetGameViewOverlays();
        ForgetChoicesInEditor();
        _fixed?.Dispose();
        _input?.Dispose();
        _executor?.Dispose();

        foreach (ScheduledSystem system in _systems)
        {
            system.Query?.Dispose();
        }

        _systems.Clear();
    }

    private bool _disposed;

    /// <summary>
    /// Resolves, runs and releases one system; the body is called through a delegate, keeping its loop out
    /// of the try/finally around the borrow, where the JIT optimizes less.
    /// </summary>
    private unsafe void RunSystem(ScheduledSystem system, float deltaTime, long frame)
    {
        ChunkCollection chunks = default;
        bool resolved = false;

        // Measured only while a profiler asks: its query and resources taken and given back with it.
        // What the Profiler's own marks allocate meanwhile is the Profiler's, not the system's.
        ISystemTimings? timings = (_phaseOf ?? this).Timings;
        long started = timings is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        long allocated = timings is null ? 0 : GC.GetAllocatedBytesForCurrentThread() - HostProfile.OwnBytes;

        // What it drew when it last ran goes now, whether or not it gets as far as running again: a
        // system that cannot run this frame draws nothing in it.
        system.Gizmos.Lines.Clear();
        system.Gizmos.Enabled = _drawsGizmos;

        // Sized on the stack per run rather than shared, because systems run concurrently and a
        // shared buffer would be the one piece of per-system state two workers could collide on.
        Span<nint> resources = system.ResourceTerms.Length == 0
            ? []
            : stackalloc nint[system.ResourceTerms.Length];

        try
        {
            lock (_native)
            {
                if (system.Query is { } query)
                {
                    chunks = query.Resolve();
                    resolved = true;
                }

                _world.ResourcePointers(system.ResourceTerms, resources);
            }
        }
        catch (Exception error)
        {
            // The body never ran, so nothing is marked and no resource was borrowed (the fetch is all or
            // nothing); the query may have resolved, and its borrows must go back.
            if (resolved)
            {
                lock (_native)
                {
                    system.Query!.Release();
                }
            }

            Report(system, error, frame, executed: false);
            return;
        }

        try
        {
            if (system.Predicted)
            {
                _world.PredictedCommands = system.Commands;
            }

            // The sections it opens are under it, while a profiler times it.
            if (timings is not null)
            {
                HostProfile.Running(system.Name, system.Plugin);
            }

            fixed (nint* resourcePointers = resources)
            {
                system.Body(new SystemContext(
                    chunks,
                    deltaTime,
                    frame,
                    resourcePointers,
                    system.ResourceTerms.Length,
                    system.Commands,
                    system.Gizmos,
                    _world.Selection));
            }

            system.ConsecutiveFailures = 0;
        }
        catch (Exception error)
        {
            Report(system, error, frame, executed: true);
        }
        finally
        {
            if (system.Predicted)
            {
                _world.PredictedCommands = null;
            }

            if (timings is not null)
            {
                HostProfile.Running(null, null);
            }

            // Even when the body threw: it wrote what it wrote, and borrows left out would break every later
            // frame. Resources are scoped to the run as components are.
            lock (_native)
            {
                if (system.Query is { } query)
                {
                    if (system.MarkChanged)
                    {
                        query.MarkChanged();
                    }

                    query.Release();
                }

                _world.ReleaseResources(system.ResourceTerms);
            }

            timings?.Ran(new SystemTiming(
                system.Name,
                system.Plugin,
                IsFixed,
                System.Diagnostics.Stopwatch.GetTimestamp() - started,
                GC.GetAllocatedBytesForCurrentThread() - HostProfile.OwnBytes - allocated));
        }
    }

    private void Report(ScheduledSystem system, Exception error, long frame, bool executed)
    {
        SystemFailure failure;

        lock (_reporting)
        {
            system.ConsecutiveFailures++;
            FailureCount++;

            failure = new SystemFailure(
                system.Id,
                system.Name,
                error,
                frame,
                system.ConsecutiveFailures,
                executed);

            // A fixed or input system's failure is told where the schedule it belongs to tells its own.
            SystemErrorHandler? handler = SystemFailed ?? _phaseOf?.SystemFailed;
            if (handler is not null)
            {
                handler(failure);
                return;
            }
        }

        WriteDefaultReport(failure);
    }

    /// <summary>
    /// The report when no handler is installed: the first failure in full, then one line per hundred, as a
    /// system throwing every frame would bury everything else (<see cref="SystemFailure.ConsecutiveFailures"/> counts them).
    /// </summary>
    private static void WriteDefaultReport(SystemFailure failure)
    {
        if (failure.ConsecutiveFailures == 1)
        {
            Log.Write(LogSeverity.Error, LogSource, failure.ToString());
        }
        else if (failure.ConsecutiveFailures % 100 == 0)
        {
            Log.Write(
                LogSeverity.Error,
                LogSource,
                $"system '{failure.Name}' has now failed {failure.ConsecutiveFailures} " +
                $"frames in a row: {failure.Exception.GetType().Name}: {failure.Exception.Message}");
        }
    }

    private void EnsureBuilt()
    {
        if (!_built)
        {
            Build();
        }
    }

    private int RequireIndex(SystemId id, string parameterName)
    {
        int index = IndexOf(id);
        if (index < 0)
        {
            throw new ArgumentException(
                $"System {id.Value} is not part of this schedule.",
                parameterName);
        }

        return index;
    }

    private int IndexOf(SystemId id)
    {
        for (int i = 0; i < _systems.Count; i++)
        {
            if (_systems[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Longest path through the dependency DAG, in systems.</summary>
    /// <param name="order">A topological order of the systems: an explicit constraint can point from a higher index to a lower.</param>
    private int ComputeCriticalPath(int[] order)
    {
        int count = _systems.Count;
        if (count == 0)
        {
            return 0;
        }

        var depth = new int[count];
        int longest = 1;

        foreach (int index in order)
        {
            depth[index] = Math.Max(depth[index], 1);
            foreach (int next in _successors[index])
            {
                depth[next] = Math.Max(depth[next], depth[index] + 1);
                longest = Math.Max(longest, depth[next]);
            }
        }

        return longest;
    }

    private sealed class ScheduledSystem(
        SystemId id,
        string name,
        Query? query,
        SystemBody body,
        bool markChanged,
        NativeResourceTerm[] resourceTerms,
        CommandBuffer commands,
        Type? plugin)
    {
        public SystemId Id { get; } = id;

        public string Name { get; } = name;

        /// <summary>The plugin that added it, or null for one no plugin did.</summary>
        public Type? Plugin { get; } = plugin;

        public Query? Query { get; } = query;

        /// <summary>Resource terms in declaration order, fetched fresh each run.</summary>
        public NativeResourceTerm[] ResourceTerms { get; } = resourceTerms;

        /// <summary>This system's own command buffer, so parallel recording needs no lock.</summary>
        public CommandBuffer Commands { get; } = commands;

        /// <summary>This system's own gizmos, for the same reason.</summary>
        public Gizmos Gizmos { get; } = new();

        public SystemBody Body { get; } = body;

        public bool MarkChanged { get; } = markChanged;

        /// <summary>Whether it is a predicted fixed system, run again in a replay; see <see cref="Predict"/>.</summary>
        public bool Predicted { get; set; }

        /// <summary>Frames failed in a row; reset the moment the body returns normally.</summary>
        public int ConsecutiveFailures { get; set; }
    }

    /// <summary>
    /// Runs the DAG across a fixed pool of worker threads, greedily: a system starts once its own
    /// predecessors are done, not a whole stage. Threads are made once and parked between frames.
    /// </summary>
    private sealed class ParallelExecutor : IDisposable
    {
        private readonly Schedule _schedule;
        private readonly ConcurrentStack<int> _ready = new();
        private readonly SemaphoreSlim _work = new(0);
        private readonly List<Thread> _threads = [];

        /// <summary>
        /// Made once and reset each frame, never replaced, so a worker signaling after its system can never
        /// count down the next frame's.
        /// </summary>
        private readonly CountdownEvent _done = new(1);

        private float _deltaTime;
        private long _frame;
        private volatile bool _shuttingDown;

        public ParallelExecutor(Schedule schedule) => _schedule = schedule;

        public void Run(float deltaTime, long frame, int workers)
        {
            _deltaTime = deltaTime;
            _frame = frame;

            EnsureWorkers(workers);

            // A worker that drains several ready systems on one wake leaves permits behind, which would pile
            // up into empty wake-ups; every worker is parked here, so the backlog is cleared.
            while (_work.Wait(0))
            {
                // Discarding a stale permit.
            }

            int count = _schedule._systems.Count;
            Array.Copy(_schedule._initialPending, _schedule._pending, count);

            _done.Reset(count);

            int seeded = 0;
            for (int i = 0; i < count; i++)
            {
                if (_schedule._pending[i] == 0)
                {
                    _ready.Push(i);
                    seeded++;
                }
            }

            _work.Release(Math.Min(seeded, _threads.Count));
            _done.Wait();
        }

        public void Dispose()
        {
            _shuttingDown = true;
            _work.Release(_threads.Count);

            foreach (Thread thread in _threads)
            {
                thread.Join(TimeSpan.FromSeconds(5));
            }

            _work.Dispose();
            _done.Dispose();
        }

        private void EnsureWorkers(int workers)
        {
            while (_threads.Count < workers)
            {
                var thread = new Thread(WorkerLoop)
                {
                    IsBackground = true,
                    Name = $"Abyss worker {_threads.Count}",
                };

                _threads.Add(thread);
                thread.Start();
            }
        }

        private void WorkerLoop()
        {
            while (true)
            {
                _work.Wait();

                if (_shuttingDown)
                {
                    return;
                }

                while (_ready.TryPop(out int index))
                {
                    RunOne(index);
                }
            }
        }

        private void RunOne(int index)
        {
            try
            {
                // RunSystem already contains system failures. Anything escaping it is an engine
                // bug or a throwing error handler; either way the frame must still complete, or
                // the main thread waits forever on a countdown that can never reach zero.
                _schedule.RunSystem(_schedule._systems[index], _deltaTime, _frame);
            }
            catch (Exception error)
            {
                Log.Write(LogSeverity.Error, LogSource, $"scheduler fault while running a system: {error}");
            }
            finally
            {
                ReleaseSuccessors(index);
                _done.Signal();
            }
        }

        private void ReleaseSuccessors(int index)
        {
            foreach (int next in _schedule._successors[index])
            {
                if (Interlocked.Decrement(ref _schedule._pending[next]) == 0)
                {
                    _ready.Push(next);
                    _work.Release();
                }
            }
        }
    }
}
