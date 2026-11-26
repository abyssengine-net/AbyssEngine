using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// A game in a browser, as the engine needs to know it: one thread, which the page lends it a frame
/// at a time.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its C# is compiled to WebAssembly against WASI</b>, which the page answers (see the engine's
/// <c>abyss_core::web</c>): <see cref="OperatingSystem.IsWasi"/> is what it is, the browser being
/// the host WASI is given by.
/// </para>
/// <para>
/// <b>There is no other thread.</b> What the engine hands to another one on a desktop — a scene
/// read off the frame, a schedule's systems run side by side — is done on the one there is, as it
/// is asked for (<see cref="OffFrame{T}"/>).
/// </para>
/// <para>
/// <b>Its frame loop starts and returns</b>: the page draws its frames and calls the game for
/// each, and the world lives on after <see cref="World.RunFrameLoop"/> has returned; see there.
/// </para>
/// </remarks>
internal static class Browser
{
    /// <summary>Whether this is a game in a browser.</summary>
    public static bool IsHost { get; } = OperatingSystem.IsWasi() || OperatingSystem.IsBrowser();

    /// <summary>
    /// Work to be done off the frame: on the thread pool, or in a browser on this thread now, the
    /// task done as it returns, faulted with what it threw.
    /// </summary>
    public static Task<T> OffFrame<T>(Func<T> work)
    {
        if (!IsHost)
        {
            return Task.Run(work);
        }

        try
        {
            return Task.FromResult(work());
        }
        catch (Exception failed)
        {
            return Task.FromException<T>(failed);
        }
    }

    /// <summary>As <see cref="OffFrame{T}(Func{T})"/>, for work that gives nothing back.</summary>
    public static Task OffFrame(Action work) => OffFrame<bool>(() =>
    {
        work();
        return true;
    });

    /// <summary>
    /// What .NET has waiting, done on the frame: each timer that is due fired — a <c>Task.Delay</c>,
    /// a <c>Timer</c>, a <c>CancelAfter</c> — then what it waits on the page for that has come, an
    /// <c>HttpClient</c>'s response or more of its body, a <c>ClientWebSocket</c>'s message, then
    /// the work queued for the thread pool run, a <c>Task.Run</c>'s, up to the pool's own 30 ms of
    /// it. Once a frame, in a browser.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The runtime waits on WASI, which a page cannot.</b> NativeAOT-LLVM's WASI runtime runs the
    /// pool's work only as its host calls <c>ThreadPoolWorkQueue.Dispatch</c> (its
    /// <c>ThreadPool.RequestWorkerThread</c> does nothing), and it waits for a timer with WASI's
    /// <c>poll</c>, which blocks until one is due (<c>TimerQueue.SetNextTimer</c>, through
    /// <c>WasiEventLoop</c>). A browser's one thread cannot block, so a web build compiles
    /// <c>SetNextTimer</c> empty (player-web/runtime.substitutions.xml) and the frame asks for the
    /// next timer here instead.
    /// </para>
    /// <para>
    /// <b>What else it waits for, it checks with WASI's <c>poll</c> on the thread pool</b>, which
    /// queues the check again for as long as anything is waited for (<c>ScheduleCheck</c>), so
    /// the pool would never run dry. The build compiles that empty too, and the frame checks once
    /// (<c>CheckPollables</c>): the page's <c>poll</c> says what has come, at once (abyss-web.js).
    /// </para>
    /// <para>
    /// <b>Reached by name</b>, as they are internal to System.Private.CoreLib: a runtime that moves
    /// them would fail here at its first frame, so BrowserRuntimeTests reads each of them in the
    /// runtime a web build compiles with.
    /// </para>
    /// </remarks>
    public static void Step()
    {
        long due = ShortestDueTime(null);
        if (due != long.MaxValue && due - Environment.TickCount64 <= 0)
        {
            TimerHandler(null, null);
        }

        CheckPollables(null, null);

        if (ThreadPool.PendingWorkItemCount > 0)
        {
            Dispatch(null);
        }
    }

    private const string TimerQueue = "System.Threading.TimerQueue, System.Private.CoreLib";

    private const string WorkQueue = "System.Threading.ThreadPoolWorkQueue, System.Private.CoreLib";

    private const string EventLoop = "System.Threading.WasiEventLoop, System.Private.CoreLib";

    /// <summary>Settles each task waiting on what the page says has come.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "CheckPollables")]
    private static extern void CheckPollables([UnsafeAccessorType(EventLoop)] object? loop, object? state);

    /// <summary>When the next timer is due, in <see cref="Environment.TickCount64"/>'s milliseconds; <see cref="long.MaxValue"/> for none.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "ShortestDueTime")]
    private static extern long ShortestDueTime([UnsafeAccessorType(TimerQueue)] object? queue);

    /// <summary>Fires every timer that is due, as the runtime's own wait would on WASI.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "TimerHandler")]
    private static extern void TimerHandler([UnsafeAccessorType(TimerQueue)] object? queue, object? state);

    /// <summary>Runs the pool's queued work until it is done or its 30 ms are up.</summary>
    [UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "Dispatch")]
    private static extern bool Dispatch([UnsafeAccessorType(WorkQueue)] object? queue);
}
