using System.Runtime.ExceptionServices;
using System.Threading.Tasks.Sources;

namespace Abyss.Core;

/// <summary>A wait of a session's, as the session steps it: asked once a frame whether it is over, and let go of once it is.</summary>
internal interface IGameWait
{
    /// <summary>Whether it is over; what asking throws ends it with that.</summary>
    bool Over();

    /// <summary>Lets it go: what follows its await is posted to its session, to run as the step ends.</summary>
    void Finish();
}

/// <summary>
/// What a game's code waits for between frames - a frame, seconds, a load, a tween - asked once a frame on the
/// engine thread until it is over, and what it ends with. A flow's waits are <see cref="ValueTask"/>s over one,
/// and each is used again once its end is read, so a flow that waits every frame makes no garbage.
/// </summary>
/// <typeparam name="TResult">What it ends with; a <see cref="bool"/> nobody reads for one that ends with nothing.</typeparam>
/// <remarks>
/// <para>
/// What it waits for is data - a frame, a number of seconds, an id, the world to ask - and a function shared by
/// every wait of its kind (a static lambda, made once), never a closure of its own.
/// </para>
/// <para>
/// Its token counts its uses: a <see cref="ValueTask"/> kept past its first await, or awaited twice, names a use
/// that is over, and is refused rather than read another wait's end. What follows its await is always posted to
/// its session's context, so it comes back on the engine thread between frames even after
/// <c>ConfigureAwait(false)</c>, and never inside the step that let it go.
/// </para>
/// </remarks>
internal sealed class GameWait<TResult> : IGameWait, IValueTaskSource<TResult>, IValueTaskSource
{
    private static readonly Stack<GameWait<TResult>> s_spare = new();
    private static readonly Lock s_spareGate = new();

    private readonly Lock _gate = new();
    private Func<GameWait<TResult>, bool>? _over;
    private Action<object?>? _continuation;
    private object? _continuationState;
    private ExecutionContext? _flow;
    private ExceptionDispatchInfo? _failed;
    private TResult _result = default!;
    private bool _done;

    private GameWait()
    {
    }

    /// <summary>Which use of it this is, which the <see cref="ValueTask"/> over it carries.</summary>
    public short Token { get; private set; }

    /// <summary>The session it waits in.</summary>
    public GameSession Session { get; private set; } = null!;

    /// <summary>The world it asks, for a wait on something of the world's.</summary>
    public World World { get; private set; } = null!;

    /// <summary>What it waits on: a frame, an asset's, a scene's or a tween's id, an animator.</summary>
    public ulong Number { get; private set; }

    /// <summary>A second number it waits on: an animation action's id.</summary>
    public ulong Other { get; private set; }

    /// <summary>The game's seconds left, for a wait on them.</summary>
    public float Left { get; set; }

    /// <summary>What else it waits on: the function an <c>Until</c> asks.</summary>
    public object? State { get; private set; }

    /// <summary>Whose code awaits it, which the function it asks is timed as; null for the engine's own, or none known.</summary>
    public ProfiledCode? Code { get; private set; }

    /// <summary>A wait, one of its kind used before where there is one, over once <paramref name="over"/> says so.</summary>
    /// <param name="session">The session it waits in.</param>
    /// <param name="world">The world it asks.</param>
    /// <param name="over">Whether it is over, asked once a frame; it calls <see cref="EndWith"/> first where it ends with something.</param>
    /// <param name="number">What it waits on.</param>
    /// <param name="other">A second number it waits on.</param>
    /// <param name="left">The game's seconds it waits.</param>
    /// <param name="state">What else it waits on.</param>
    /// <param name="code">Whose code awaits it, where the function it asks is that code's.</param>
    public static GameWait<TResult> Rent(GameSession session, World world, Func<GameWait<TResult>, bool> over, ulong number = 0, ulong other = 0, float left = 0f, object? state = null, ProfiledCode? code = null)
    {
        GameWait<TResult>? wait;
        lock (s_spareGate)
        {
            s_spare.TryPop(out wait);
        }

        wait ??= new GameWait<TResult>();
        wait.Session = session;
        wait.World = world;
        wait._over = over;
        wait.Number = number;
        wait.Other = other;
        wait.Left = left;
        wait.State = state;
        wait.Code = code;
        return wait;
    }

    /// <summary>What it ends with, as its function says it is over.</summary>
    public void EndWith(TResult result) => _result = result;

    /// <inheritdoc/>
    public bool Over()
    {
        try
        {
            return _over!(this);
        }
        catch (Exception failed)
        {
            _failed = ExceptionDispatchInfo.Capture(failed);
            return true;
        }
    }

    /// <inheritdoc/>
    public void Finish()
    {
        Action<object?>? continuation;
        object? state;
        ExecutionContext? flow;
        lock (_gate)
        {
            _done = true;
            (continuation, state, flow) = (_continuation, _continuationState, _flow);
            (_continuation, _continuationState, _flow) = (null, null, null);
        }

        if (continuation is not null)
        {
            Session.Resume(continuation, state, flow);
        }
    }

    /// <inheritdoc/>
    public ValueTaskSourceStatus GetStatus(short token)
    {
        Check(token);
        lock (_gate)
        {
            return !_done ? ValueTaskSourceStatus.Pending
                : _failed is null ? ValueTaskSourceStatus.Succeeded
                : _failed.SourceException is OperationCanceledException ? ValueTaskSourceStatus.Canceled
                : ValueTaskSourceStatus.Faulted;
        }
    }

    /// <inheritdoc/>
    public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
    {
        ArgumentNullException.ThrowIfNull(continuation);
        Check(token);

        // An await in an async method flows its own context and asks for none here; only one made by hand does.
        ExecutionContext? flow = (flags & ValueTaskSourceOnCompletedFlags.FlowExecutionContext) != 0 ? ExecutionContext.Capture() : null;
        lock (_gate)
        {
            if (!_done)
            {
                (_continuation, _continuationState, _flow) = (continuation, state, flow);
                return;
            }
        }

        // Over between the awaiter's asking and here: posted all the same, as an await expects it not run inline.
        Session.Resume(continuation, state, flow);
    }

    /// <inheritdoc/>
    public TResult GetResult(short token)
    {
        Check(token);
        ExceptionDispatchInfo? failed;
        TResult result;
        lock (_gate)
        {
            if (!_done)
            {
                throw new InvalidOperationException("A flow's wait was read before it was over: await it.");
            }

            (failed, result) = (_failed, _result);
        }

        Recycle();
        failed?.Throw();
        return result;
    }

    /// <inheritdoc/>
    void IValueTaskSource.GetResult(short token) => GetResult(token);

    private void Check(short token)
    {
        if (token != Token)
        {
            throw new InvalidOperationException("A flow's wait is awaited once: this one was awaited before, and is over.");
        }
    }

    /// <summary>Puts it by for the next wait of its kind, its token moved on so what still holds this use is refused.</summary>
    private void Recycle()
    {
        lock (_gate)
        {
            Token++;
            _done = false;
            (_over, _failed, _result) = (null, null, default!);
        }

        (Session, World, State, Code) = (null!, null!, null, null);
        (Number, Other, Left) = (0, 0, 0f);
        lock (s_spareGate)
        {
            s_spare.Push(this);
        }
    }
}
