using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>AppKit's critical alert, run before the engine has started: what the editor says on a Mac when it cannot open.</summary>
/// <remarks>On the main thread, as AppKit wants, which is the one <c>Main</c> runs on.</remarks>
internal static partial class MacAlert
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";

    /// <summary>An application in the Dock with a menu bar, which an alert needs to be in front.</summary>
    private const nint ActivationPolicyRegular = 0;

    /// <summary><c>NSAlertStyleCritical</c>: the warning sign over the application's icon.</summary>
    private const nint StyleCritical = 2;

    /// <summary>Shows <paramref name="text"/> under <paramref name="title"/> until its OK is clicked; nothing where AppKit cannot be loaded.</summary>
    public static void Show(string title, string text)
    {
        if (!NativeLibrary.TryLoad(AppKit, out _))
        {
            return;
        }

        nint pool = AutoreleasePoolPush();
        try
        {
            nint application = Send(Class("NSApplication"), Selector("sharedApplication"));
            Send(application, Selector("setActivationPolicy:"), ActivationPolicyRegular);
            Send(application, Selector((byte)Send(application, Selector("respondsToSelector:"), Selector("activate")) != 0 ? "activate" : "activateIgnoringOtherApps:"), 1);

            nint alert = Send(Send(Class("NSAlert"), Selector("alloc")), Selector("init"));
            Send(alert, Selector("setAlertStyle:"), StyleCritical);
            Send(alert, Selector("setMessageText:"), Text(title));
            Send(alert, Selector("setInformativeText:"), Text(text));
            Send(alert, Selector("runModal"));
            Send(alert, Selector("release"));
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    // An NSString the pool round the call releases.
    private static nint Text(string text) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), text);

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint AutoreleasePoolPush();

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void AutoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);
}
