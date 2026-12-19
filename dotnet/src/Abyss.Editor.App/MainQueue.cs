using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>
/// Work run on macOS's main thread from another, through its main dispatch queue, as AppKit wants for a window
/// it makes: a file dialog's panel is made there or not at all.
/// </summary>
/// <remarks>
/// <para>
/// The work waits in the main queue until the main thread's run loop takes it, between the editor's frames rather
/// than inside one, so a dialog's own modal loop never runs inside winit's handler of an event. The calling thread
/// waits for it, as <c>dispatch_sync</c> waits (libdispatch's <c>queue.h</c>); on the main thread itself the work
/// runs at once, as waiting there for the main queue would wait forever.
/// </para>
/// <para>
/// Its answer comes back to the caller, and so does what it throws: nothing is thrown through libdispatch.
/// </para>
/// </remarks>
internal static unsafe partial class MainQueue
{
    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    /// <summary>The main dispatch queue: what C's <c>dispatch_get_main_queue()</c> is, the address of <c>_dispatch_main_q</c>.</summary>
    private static readonly Lazy<nint> s_main = new(() => NativeLibrary.GetExport(NativeLibrary.Load(LibSystem), "_dispatch_main_q"));

    /// <summary>Runs <paramref name="work"/> on the main thread, waiting for it, and gives back its answer or throws what it threw.</summary>
    public static T Run<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return pthread_main_np() != 0 ? work() : Run(s_main.Value, work);
    }

    /// <summary>Runs <paramref name="work"/> on <paramref name="queue"/>, waiting for it, and gives back its answer or throws what it threw.</summary>
    internal static T Run<T>(nint queue, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var call = new Call<T>(work);
        GCHandle handle = GCHandle.Alloc(call);
        try
        {
            dispatch_sync_f(queue, GCHandle.ToIntPtr(handle), &Invoke);
        }
        finally
        {
            handle.Free();
        }

        call.Error?.Throw();
        return call.Answer!;
    }

    /// <summary>A serial queue of its own, for a test; let go of with <see cref="Release"/>.</summary>
    internal static nint NewQueue(string label) => dispatch_queue_create(label, 0);

    /// <summary>Lets go of a queue <see cref="NewQueue"/> made.</summary>
    internal static void Release(nint queue) => dispatch_release(queue);

    [UnmanagedCallersOnly]
    private static void Invoke(nint context) => ((ICall)GCHandle.FromIntPtr(context).Target!).Invoke();

    /// <summary>What the queue calls, whatever its answer's type.</summary>
    private interface ICall
    {
        void Invoke();
    }

    /// <summary>The work, and what it answered or threw.</summary>
    private sealed class Call<T>(Func<T> work) : ICall
    {
        public T? Answer { get; private set; }

        public ExceptionDispatchInfo? Error { get; private set; }

        public void Invoke()
        {
            try
            {
                Answer = work();
            }
            catch (Exception error)
            {
                Error = ExceptionDispatchInfo.Capture(error);
            }
        }
    }

    [LibraryImport(LibSystem)]
    private static partial void dispatch_sync_f(nint queue, nint context, delegate* unmanaged<nint, void> work);

    [LibraryImport(LibSystem, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint dispatch_queue_create(string label, nint attributes);

    [LibraryImport(LibSystem)]
    private static partial void dispatch_release(nint queue);

    [LibraryImport(LibSystem)]
    private static partial int pthread_main_np();
}
