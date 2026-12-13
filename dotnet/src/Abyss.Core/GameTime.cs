using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The game's clock, from <see cref="World.Time"/>: how much game time this frame took, how much has
/// passed since the game started, how often its fixed systems run, and its time scale.
/// </summary>
/// <remarks>
/// <para>
/// This is game time, not real time: it stands still while the game is paused, runs at
/// <see cref="Scale"/>, and advances at most the project's Maximum Allowed Timestep per frame.
/// <see cref="UnscaledDeltaTime"/> is the real time that passed, for things that run at their own pace
/// whatever game time does, such as a pause menu's animation.
/// </para>
/// <para>
/// It is read from the engine once, as the frame starts, so every system in a frame sees the same
/// values, from any thread. Inside a fixed step, while the fixed systems run, <see cref="DeltaTime"/> is
/// the step and <see cref="ElapsedTime"/> the fixed clock's, matching each fixed system's
/// <see cref="SystemContext.DeltaTime"/>. A world whose frames the engine does not run
/// (<see cref="World.RunFrameLoop"/>) has no clock: <see cref="HasClock"/> is false, and whatever runs
/// it supplies the elapsed time.
/// </para>
/// </remarks>
public sealed class GameTime
{
    private readonly World _world;
    private NativeFrameTime _frame;
    private NativeFrameTime _step;
    private bool _stepping;

    /// <summary>The step begun as a replay ran again the steps before it, kept until it ends.</summary>
    private NativeFrameTime _replayed;

    private bool _replaying;

    internal GameTime(World world)
    {
        _world = world;
        _frame.Scale = 1f;
        _frame.FixedDelta = (float)(1.0 / 60.0);
    }

    /// <summary>Whether the engine runs this world's frames, and so gives it a clock to read.</summary>
    public bool HasClock => _frame.Clocked != 0;

    /// <summary>
    /// Seconds of the game's time this frame: none while the game is paused, scaled, and no more than
    /// the largest step. Inside a fixed step, the step.
    /// </summary>
    public float DeltaTime => _stepping ? _step.Delta : _frame.Delta;

    /// <summary>Seconds that really passed since the previous frame, whatever the game's time did.</summary>
    public float UnscaledDeltaTime => _stepping ? _step.UnscaledDelta : _frame.UnscaledDelta;

    /// <summary>Seconds of the game's time since it started: since Play, in the editor. Inside a fixed step, the fixed clock's.</summary>
    public double ElapsedTime => _stepping ? _step.Elapsed : _frame.Elapsed;

    /// <summary>Seconds between two runs of the game's fixed systems: the project's Fixed Timestep.</summary>
    public float FixedDeltaTime => _stepping ? _step.FixedDelta : _frame.FixedDelta;

    /// <summary>
    /// How far the game's time is past its last fixed step, as a part of a step from 0 to 1: how far
    /// between where the last two steps put something to draw it, so it moves smoothly at any frame
    /// rate. 0 inside a fixed step.
    /// </summary>
    public float FixedOverstep => _stepping ? 0f : _frame.FixedOverstep;

    /// <summary>Whether the game's fixed systems are running: inside a fixed step.</summary>
    public bool InFixedStep => _stepping;

    /// <summary>
    /// How many fixed steps this world has begun, never counted again from zero as <see cref="FixedSteps"/> is at
    /// Play: what something kept for one step knows it by.
    /// </summary>
    internal long StepsBegun { get; private set; }

    /// <summary>
    /// How many fixed steps the game has taken since it started: since Play, in the editor. Inside a fixed step, this
    /// one's number, counting from 1. Unlike <see cref="ElapsedTime"/>, a whole number that is the same on every machine
    /// for the same step: what a server and its players name a step by.
    /// </summary>
    public long FixedSteps => (long)(_stepping ? _step.FixedSteps : _frame.FixedSteps);

    /// <summary>
    /// How fast the game's time runs: 1 as fast as time passes, 0.5 at half speed, 0 not at all.
    /// Set, it runs at that from the next frame; the project's Time Scale is what it starts at.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Below 0, above <see cref="TimeSettings.Fastest"/>, or not a number.</exception>
    public float Scale
    {
        get => _stepping ? _step.Scale : _frame.Scale;
        set
        {
            if (!(value >= 0f && value <= TimeSettings.Fastest))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, $"Time runs from 0 to {TimeSettings.Fastest} times as fast as it passes.");
            }

            _world.SetTimeScale(value);
            _frame.Scale = value;
            _step.Scale = value;
        }
    }

    /// <summary>Takes a frame's time, as the engine hands it over.</summary>
    internal void Frame(in NativeFrameTime time)
    {
        _frame = time;
        _stepping = false;
    }

    /// <summary>Takes a fixed step's time, for as long as the step runs.</summary>
    internal void BeginStep(in NativeFrameTime time)
    {
        _step = time;
        _stepping = true;
        StepsBegun++;
    }

    /// <summary>
    /// A fixed step of <paramref name="step"/> seconds, run by no engine's clock - a world with no frame
    /// loop, a test's - for as long as it runs: its fixed clock moved on by it, at the frame's scale.
    /// </summary>
    /// <returns>Whether it was begun here; false inside a step the engine began, which is the engine's to end.</returns>
    internal bool BeginUnclockedStep(float step)
    {
        if (_stepping)
        {
            return false;
        }

        _step = _frame with { Elapsed = _step.Elapsed + step, Delta = step, UnscaledDelta = step, FixedDelta = step, FixedOverstep = 0f, FixedSteps = _step.FixedSteps + 1 };
        _stepping = true;
        StepsBegun++;
        return true;
    }

    /// <summary>The fixed step is over.</summary>
    internal void EndStep() => _stepping = false;

    /// <summary>
    /// Runs again the fixed step numbered <paramref name="fixedSteps"/>, one taken before the step begun now, for a
    /// replay (<see cref="GameNetwork.IsReplaying"/>): its number, and the fixed clock as it was then.
    /// </summary>
    internal void BeginReplay(long fixedSteps)
    {
        if (!_replaying)
        {
            _replayed = _step;
            _replaying = true;
        }

        long back = (long)_replayed.FixedSteps - fixedSteps;
        _step = _replayed with { FixedSteps = (ulong)fixedSteps, Elapsed = _replayed.Elapsed - (back * (double)_replayed.FixedDelta) };
    }

    /// <summary>The replay is over: the step begun before it is the clock's again.</summary>
    internal void EndReplay()
    {
        if (_replaying)
        {
            _step = _replayed;
            _replaying = false;
        }
    }

    /// <summary>What new settings say, read before the next frame does.</summary>
    internal void Settled(TimeSettings settings)
    {
        _frame.Scale = (float)settings.TimeScale;
        _frame.FixedDelta = (float)settings.FixedTimestep;
    }
}

public sealed unsafe partial class World
{
    private GameTime? _time;

    /// <summary>
    /// The game's clock: this frame's share of the game's time, the time since it started, its fixed
    /// step and how fast it runs. See <see cref="GameTime"/>.
    /// </summary>
    public GameTime Time => _time ??= new GameTime(this);

    /// <summary>How fast the game's time runs from now on; see <see cref="GameTime.Scale"/>.</summary>
    internal void SetTimeScale(float scale)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_time_set_scale(_handle, scale));
    }
}
