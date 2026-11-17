using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// The game's clock, as <see cref="World.Time"/> gives it: how much of the game's time this frame
/// took, how much has passed since the game started, how often its fixed systems run, and how fast
/// its time runs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The game's time, not the time that passed.</b> It stands still while the game is paused,
/// runs at <see cref="Scale"/>, and moves on by no more than the project's Maximum Allowed Timestep
/// in one frame. <see cref="UnscaledDeltaTime"/> is the time that really passed, for what goes on
/// at its own pace whatever the game's time does — a pause menu's animation.
/// </para>
/// <para>
/// <b>Read once a frame</b>, from the engine as the frame starts, so every system of one frame reads
/// the same numbers, from any thread. Inside a fixed step — while the game's fixed systems run —
/// <see cref="DeltaTime"/> is the step and <see cref="ElapsedTime"/> the fixed clock's, as each
/// fixed system's <see cref="SystemContext.DeltaTime"/> is.
/// </para>
/// <para>
/// A world whose frames are not run by the engine (<see cref="World.RunFrameLoop"/>) has no clock to
/// read: <see cref="HasClock"/> is false, and whatever runs it says how much time passed.
/// </para>
/// </remarks>
public sealed class GameTime
{
    private readonly World _world;
    private NativeFrameTime _frame;
    private NativeFrameTime _step;
    private bool _stepping;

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
    }

    /// <summary>
    /// A fixed step of <paramref name="step"/> seconds, run by no engine's clock — a world with no frame
    /// loop, a test's — for as long as it runs: its fixed clock moved on by it, at the frame's scale.
    /// </summary>
    /// <returns>Whether it was begun here; false inside a step the engine began, which is the engine's to end.</returns>
    internal bool BeginUnclockedStep(float step)
    {
        if (_stepping)
        {
            return false;
        }

        _step = _frame with { Elapsed = _step.Elapsed + step, Delta = step, UnscaledDelta = step, FixedDelta = step, FixedOverstep = 0f };
        _stepping = true;
        return true;
    }

    /// <summary>The fixed step is over.</summary>
    internal void EndStep() => _stepping = false;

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
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_time_set_scale(_handle, scale), nameof(AbyssFfi.abyss_time_set_scale));
    }
}
