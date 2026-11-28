using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Core;

/// <summary>
/// A Mac's own ways to quit a built game, which pass its window by: Quit in its application menu,
/// Cmd+Q, the Dock's Quit, and logging out. While the game holds its quit they are asked of it, as
/// its window's close is (<see cref="GameApplication.HoldQuit"/>); otherwise they end it as before.
/// </summary>
/// <remarks>
/// <para>
/// AppKit asks its application's delegate <c>applicationShouldTerminate:</c> before it ends the
/// process. winit's delegate has no such method (winit 0.30.13, Apache-2.0,
/// <c>src/platform_impl/macos/app_state.rs:63-73</c>), so AppKit ends the game at once. The method
/// added to its class here answers Cancel while the game holds its quit, and says the quit was
/// asked; otherwise Now, which is what AppKit did without it.
/// </para>
/// <para>
/// Cancel also cancels a log out, as a document with unsaved changes does. AppKit, the frames and
/// the answer are all on the main thread.
/// </para>
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacQuit
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary><c>NSTerminateCancel</c>.</summary>
    private const nuint Cancel = 0;

    /// <summary><c>NSTerminateNow</c>.</summary>
    private const nuint Now = 1;

    private static bool s_held;
    private static bool s_asked;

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

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nuint ShouldTerminate(nint self, nint command, nint sender)
    {
        if (!s_held)
        {
            return Now;
        }

        s_asked = true;
        return Cancel;
    }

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
}
