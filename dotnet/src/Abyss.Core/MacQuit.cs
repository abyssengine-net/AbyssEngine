using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Core;

/// <summary>
/// A Mac's own ways to quit a built game, which bypass its window: Quit in the application menu, Cmd+Q,
/// the Dock's Quit, and logging out. While the game holds its quit they ask the game, as the window's
/// close does (<see cref="GameApplication.HoldQuit"/>); otherwise they end it as the window's close does,
/// its plugins told first.
/// </summary>
/// <remarks>
/// AppKit asks its application delegate <c>applicationShouldTerminate:</c> before ending the process.
/// winit's delegate has no such method (winit 0.30.13, Apache-2.0,
/// <c>src/platform_impl/macos/app_state.rs:63-73</c>), so AppKit would end the game at once, and the
/// game's frames would never see that it ends: its plugins' Stopping, where games save, would not run.
/// The method added to its class here records that a quit was requested and answers Cancel while the
/// game holds its quit, and otherwise Later: AppKit waits, running its loop in the modal panel mode,
/// where winit's frames go on, while the game quits through its frame loop, and is then answered yes
/// (<see cref="Reply"/>), which ends the process. Cancel also cancels a log out, as a document with
/// unsaved changes does; Later lets it go on once answered. AppKit, the frames and the answers are all
/// on the main thread.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacQuit
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary><c>NSTerminateCancel</c>.</summary>
    private const nuint Cancel = 0;

    /// <summary><c>NSTerminateLater</c>.</summary>
    private const nuint Later = 2;

    private const string LibSystem = "/usr/lib/libSystem.B.dylib";

    private static bool s_held;
    private static bool s_asked;
    private static bool s_waiting;

    /// <summary>
    /// Adds the method to the class of the application's delegate, which is there once the window
    /// is: false while there is none yet, to be tried again. One that answers the question already
    /// keeps its answer, which is logged.
    /// </summary>
    internal static bool Install()
    {
        nint application = Send(Class("NSApplication"), Selector("sharedApplication"));
        nint answering = application == 0 ? 0 : Send(application, Selector("delegate"));
        if (answering == 0)
        {
            return false;
        }

        nint implementation = (nint)(delegate* unmanaged[Cdecl]<nint, nint, nint, nuint>)&ShouldTerminate;
        if (AddMethod(ClassOf(answering), Selector("applicationShouldTerminate:"), implementation, "Q@:@") == 0)
        {
            Log.Write(LogSeverity.Warning, "player", "the Mac's Quit ends the game without asking it: its application already answers whether it may end");
        }

        return true;
    }

    /// <summary>Whether the game holds its quit, said each frame, which the next question is answered by.</summary>
    internal static bool Held
    {
        set => s_held = value;
    }

    /// <summary>Whether a quit was asked since this was last asked: once a quit.</summary>
    internal static bool TakeAsked()
    {
        bool asked = s_asked;
        s_asked = false;
        return asked;
    }

    /// <summary>Whether AppKit waits for the game to answer a quit it asked, which <see cref="Reply"/> answers.</summary>
    internal static bool Waiting => s_waiting;

    /// <summary>
    /// What AppKit is answered when it asks whether the game may end, as it is told whether the game holds
    /// its quit: Cancel while it does, and otherwise Later, AppKit waiting for <see cref="Reply"/>. Either way
    /// the game is asked to quit (<see cref="TakeAsked"/>).
    /// </summary>
    internal static nuint Answering(bool held)
    {
        s_asked = true;
        if (held)
        {
            return Cancel;
        }

        s_waiting = true;
        return Later;
    }

    /// <summary>
    /// Answers the quit AppKit waits on: the process ended where <paramref name="end"/>, which AppKit does
    /// in the answer, and kept where not. Answered from the main queue once the frame that calls it is
    /// over, as that frame is winit's to finish, and AppKit serves the main queue while it waits.
    /// </summary>
    internal static void Reply(bool end)
    {
        if (!s_waiting)
        {
            return;
        }

        s_waiting = false;
        DispatchAsync(NativeLibrary.GetExport(NativeLibrary.Load(LibSystem), "_dispatch_main_q"), end ? 1 : 0, &Answer);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint ShouldTerminate(nint self, nint command, nint sender) => Answering(s_held);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Answer(nint end) =>
        SendByte(Send(Class("NSApplication"), Selector("sharedApplication")), Selector("replyToApplicationShouldTerminate:"), (byte)end);

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "object_getClass")]
    private static partial nint ClassOf(nint instance);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "class_addMethod", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte AddMethod(nint target, nint selector, nint implementation, string types);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void SendByte(nint receiver, nint selector, byte argument);

    [LibraryImport(LibSystem, EntryPoint = "dispatch_async_f")]
    private static partial void DispatchAsync(nint queue, nint context, delegate* unmanaged[Cdecl]<nint, void> work);
}
