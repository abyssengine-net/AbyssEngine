using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A build on the editor's taskbar button, through the shell's <c>ITaskbarList3</c>: green as far as it is, the green
/// that runs to and fro while it cannot say, red for a failure unseen. Called on the editor's thread, a single-threaded
/// apartment (<c>[STAThread]</c> on <c>Main</c>), which the object asks for.
/// </summary>
/// <remarks>
/// Windows forgets a button's progress when Explorer starts again and makes the taskbar anew, and refuses it for a
/// window whose button is not made yet; both are told by the <c>TaskbarButtonCreated</c> message, which the window is
/// subclassed to hear, and what is shown is told again then.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsTaskbar : ITaskbarPlatform, IDisposable
{
    // The engine's own subclass of the window, for moving it, is 0xAB55 (abyss-core window/moving.rs).
    private const nuint Subclass = 0xAB56;

    private const int InProcessServer = 0x1;
    private const uint NcDestroy = 0x0082;
    private const uint AllowMessage = 1;

    // TBPFLAG, shobjidl_core.h.
    private const int NoProgress = 0x0;
    private const int Indeterminate = 0x1;
    private const int Normal = 0x2;
    private const int Error = 0x4;

    // ITaskbarList3's methods by their place in its table: IUnknown's three, ITaskbarList's five, ITaskbarList2's one.
    private const int ReleaseSlot = 2;
    private const int HrInitSlot = 3;
    private const int SetProgressValueSlot = 9;
    private const int SetProgressStateSlot = 10;

    private static readonly Guid TaskbarListClass = new("56FDF344-FD6D-11D0-958A-006097C9A090");
    private static readonly Guid TaskbarList3 = new("EA1AFB91-9E28-4B86-90E9-9E9F8A5EEFAF");

    private static uint s_buttonCreated;
    private static int s_lost;

    private readonly nint _window;
    private nint _list;

    private WindowsTaskbar(nint window, nint list)
    {
        _window = window;
        _list = list;
    }

    /// <summary>The taskbar of <paramref name="window"/>; null where the shell has none, as on Windows Server Core.</summary>
    public static WindowsTaskbar? For(nint window)
    {
        if (CoCreateInstance(in TaskbarListClass, 0, InProcessServer, in TaskbarList3, out nint list) < 0 || list == 0)
        {
            return null;
        }

        WindowsTaskbar taskbar = new(window, list);
        if (taskbar.Call(HrInitSlot) < 0)
        {
            taskbar.Dispose();
            return null;
        }

        s_buttonCreated = RegisterWindowMessageW("TaskbarButtonCreated");
        if (s_buttonCreated != 0)
        {
            // Explorer runs below an editor run as administrator, whose messages Windows would otherwise not let in.
            _ = ChangeWindowMessageFilterEx(window, s_buttonCreated, AllowMessage, 0);
            _ = SetWindowSubclass(window, &Heard, Subclass, 0);
        }

        return taskbar;
    }

    /// <inheritdoc/>
    public bool Show(TaskbarProgress progress)
    {
        if (_list == 0)
        {
            return false;
        }

        int state = progress.State switch
        {
            TaskbarState.Working => Indeterminate,
            TaskbarState.Progress => Normal,
            TaskbarState.Failed => Error,
            _ => NoProgress,
        };

        // The state first, so a failure is not green for a moment: a value given while none is shown turns it Normal.
        int result = SetProgressState(state);
        if (result >= 0 && progress.State is TaskbarState.Progress or TaskbarState.Failed)
        {
            ulong done = progress.State is TaskbarState.Failed ? Taskbar.Steps : (ulong)MathF.Round(progress.Fraction * Taskbar.Steps);
            result = SetProgressValue(done, Taskbar.Steps);
        }

        return result >= 0;
    }

    /// <inheritdoc/>
    public bool TakeLost() => Interlocked.Exchange(ref s_lost, 0) != 0;

    /// <summary>Lets go of the shell's object and of the window's subclass.</summary>
    public void Dispose()
    {
        _ = RemoveWindowSubclass(_window, &Heard, Subclass);
        if (_list != 0)
        {
            _ = Call(ReleaseSlot);
            _list = 0;
        }
    }

    /// <summary>The window's messages, seen first: the taskbar made its button, and the window is going.</summary>
    [UnmanagedCallersOnly]
    private static nint Heard(nint window, uint message, nint w, nint l, nuint id, nuint data)
    {
        if (message == s_buttonCreated && s_buttonCreated != 0)
        {
            Interlocked.Exchange(ref s_lost, 1);
        }
        else if (message == NcDestroy)
        {
            _ = RemoveWindowSubclass(window, &Heard, Subclass);
        }

        return DefSubclassProc(window, message, w, l);
    }

    private nint Method(int slot) => (*(nint**)_list)[slot];

    private int Call(int slot) => ((delegate* unmanaged<nint, int>)Method(slot))(_list);

    private int SetProgressState(int state) =>
        ((delegate* unmanaged<nint, nint, int, int>)Method(SetProgressStateSlot))(_list, _window, state);

    private int SetProgressValue(ulong done, ulong total) =>
        ((delegate* unmanaged<nint, nint, ulong, ulong, int>)Method(SetProgressValueSlot))(_list, _window, done, total);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid type, nint outer, int context, in Guid face, out nint made);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessageW(string name);

    [LibraryImport("user32.dll")]
    private static partial int ChangeWindowMessageFilterEx(nint window, uint message, uint action, nint changed);

    [LibraryImport("comctl32.dll")]
    private static partial int SetWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> procedure, nuint id, nuint data);

    [LibraryImport("comctl32.dll")]
    private static partial int RemoveWindowSubclass(nint window, delegate* unmanaged<nint, uint, nint, nint, nuint, nuint, nint> procedure, nuint id);

    [LibraryImport("comctl32.dll")]
    private static partial nint DefSubclassProc(nint window, uint message, nint w, nint l);
}
