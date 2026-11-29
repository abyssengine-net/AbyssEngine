using System.Runtime.CompilerServices;

namespace Abyss.Core;

/// <summary>
/// What the engine needs to know about a game in a browser: it has one thread, which the page lends
/// it a frame at a time.
/// </summary>
/// <remarks>
/// Its C# is compiled to WebAssembly against WASI, which the page implements (see the engine's
/// <c>abyss_core::web</c>), so <see cref="OperatingSystem.IsWasi"/> identifies it, the browser being
/// the WASI host. There is no other thread: work a desktop hands to another thread (a scene read off
/// the frame, a schedule's systems run in parallel) runs on the one thread when requested
/// (<see cref="OffFrame{T}"/>). Its frame loop starts and returns: the page draws frames and calls the
/// game for each, and the world lives on after <see cref="World.RunFrameLoop"/> returns.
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
    /// Runs what .NET has waiting, on the frame: every due timer (<c>Task.Delay</c>, <c>Timer</c>,
    /// <c>CancelAfter</c>), then whatever it awaits from the page that has arrived (an <c>HttpClient</c>
    /// response or more of its body, a <c>ClientWebSocket</c> message), then the work queued to the thread
    /// pool (a <c>Task.Run</c>'s), up to the pool's own 30 ms. Once a frame, in a browser.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The runtime waits on WASI, which a page cannot. NativeAOT-LLVM's WASI runtime runs pool work only
    /// when its host calls <c>ThreadPoolWorkQueue.Dispatch</c> (its <c>ThreadPool.RequestWorkerThread</c>
    /// does nothing), and waits for a timer with WASI's <c>poll</c>, which blocks until one is due
    /// (<c>TimerQueue.SetNextTimer</c>, through <c>WasiEventLoop</c>). A browser's single thread cannot
    /// block, so a web build compiles <c>SetNextTimer</c> empty (player-web/runtime.substitutions.xml) and
    /// the frame asks for the next timer here instead.
    /// </para>
    /// <para>
    /// Everything else it waits for is checked with WASI's <c>poll</c> on the thread pool, which requeues
    /// the check while anything is pending (<c>ScheduleCheck</c>), so the pool would never drain. The
    /// build compiles that empty too, and the frame checks once (<c>CheckPollables</c>); the page's
    /// <c>poll</c> reports what has arrived immediately (abyss-web.js).
    /// </para>
    /// <para>
    /// These members are internal to System.Private.CoreLib and reached by name, so a runtime that moves
    /// them fails at the first frame; BrowserRuntimeTests checks each of them in the runtime a web build
    /// compiles with.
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
