using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.Gui;

/// <summary>
/// <see cref="Desktop"/>'s answers on a Mac, from AppKit and Core Graphics: the cursor's desktop
/// position and the window under it, a panel's window kept above the editor's, returning the keyboard
/// to the main window, and each screen's area outside the menu bar and the Dock.
/// </summary>
/// <remarks>
/// <para>
/// Desktop coordinates are winit's, which the engine places windows and monitors in: points from the
/// top left of the main display (the one with the menu bar) times the window's scale. AppKit's origin
/// is that display's bottom left, so points to or from it are flipped over that display's height.
/// </para>
/// <para>
/// Panels are kept above, not owned: AppKit's nearest equivalent of an owned window is a child window,
/// which moves with its parent, so a torn-off panel would follow the editor's window around, unlike an
/// owned window on Windows. Instead a panel's window floats, like a Mac application's palettes, above
/// every ordinary window, and hides while another application is in front.
/// </para>
/// <para>
/// A window handle here is its <c>NSView</c>, as the engine gives it, and its window is asked of the
/// view. Everything runs on the main thread, which AppKit and the editor's frames share.
/// </para>
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacDesktop
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary><c>NSFloatingWindowLevel</c>: above every ordinary window, as a palette is.</summary>
    private const nint FloatingLevel = 3;

    /// <summary><c>NSModalPanelWindowLevel</c>: above the floating level, as a dialog is above an application's palettes.</summary>
    private const nint ModalPanelLevel = 8;

    /// <summary><c>NSWindowCollectionBehaviorFullScreenAuxiliary</c>: shown over the editor's window when it fills the screen.</summary>
    private const nuint FullScreenAuxiliary = 1 << 8;

    /// <summary>Where the cursor is on the desktop, in physical pixels at <paramref name="scale"/>, or null if nobody can say.</summary>
    public static Vector2? Cursor(float scale)
    {
        nint now = CGEventCreate(0);
        if (now == 0)
        {
            return null;
        }

        Point at = CGEventGetLocation(now);
        CFRelease(now);
        return new Vector2((float)at.X, (float)at.Y) * scale;
    }

    /// <summary>Moves the cursor to a point on the desktop, in physical pixels at <paramref name="scale"/>, saying whether it went.</summary>
    /// <remarks>
    /// Core Graphics holds back the mouse's events for a quarter of a second after it moves the cursor, unless the
    /// cursor is joined to the mouse again at once, which is what ends that wait.
    /// </remarks>
    public static bool MoveCursor(Vector2 at, float scale)
    {
        if (CGWarpMouseCursorPosition(new Point { X = at.X / scale, Y = at.Y / scale }) != 0)
        {
            return false;
        }

        CGAssociateMouseAndMouseCursorPosition(1);
        return true;
    }

    /// <summary>
    /// The window at a point on the desktop, in physical pixels at <paramref name="scale"/>, whoever's it is - the
    /// frontmost one a click there would reach - as its window number; zero for none.
    /// </summary>
    public static ulong WindowAt(float x, float y, float scale)
    {
        var at = new Point { X = x / scale, Y = MainHeight() - (y / scale) };
        nint found = SendPoint(Class("NSWindow"), Selector("windowNumberAtPoint:belowWindowWithWindowNumber:"), at, 0);
        return found > 0 ? (ulong)found : 0;
    }

    /// <summary>The window number of the window a view is in, to set beside <see cref="WindowAt"/>'s; zero for none.</summary>
    public static ulong WindowNumber(ulong view)
    {
        nint window = WindowOf(view);
        nint number = window == 0 ? 0 : Send(window, Selector("windowNumber"));
        return number > 0 ? (ulong)number : 0;
    }

    /// <summary>Keeps a panel's window above the editor's, and out of sight while another application is in front.</summary>
    public static void KeepAbove(ulong view) => Float(view, FloatingLevel);

    /// <summary>
    /// Keeps a dialog's window above every window of the editor's, the panels' too, and out of sight while
    /// another application is in front.
    /// </summary>
    /// <remarks>
    /// AppKit's own modal windows run a loop of their own until they close (<c>runModalForWindow:</c>), which
    /// would stop the editor's frames, so the dialog is a window above the rest instead; the runtime gives it
    /// the keyboard back whenever another of the editor's windows takes it.
    /// </remarks>
    public static void KeepAboveAll(ulong view) => Float(view, ModalPanelLevel);

    /// <summary>Puts a window at a level above ordinary windows, hidden while another application is in front.</summary>
    private static void Float(ulong view, nint level)
    {
        nint window = WindowOf(view);
        if (window == 0)
        {
            return;
        }

        Send(window, Selector("setLevel:"), level);
        Send(window, Selector("setHidesOnDeactivate:"), 1);
        nint behavior = Send(window, Selector("collectionBehavior"));
        Send(window, Selector("setCollectionBehavior:"), behavior | (nint)FullScreenAuxiliary);
    }

    /// <summary>Gives a window the keyboard, bringing it to the front.</summary>
    public static void Activate(ulong view)
    {
        nint window = WindowOf(view);
        if (window != 0)
        {
            Send(window, Selector("makeKeyAndOrderFront:"), 0);
        }
    }

    /// <summary>
    /// The visible part of the screen a point on the desktop is on, or of the main one for a point on none, in
    /// physical pixels at <paramref name="scale"/>: the screen less the menu bar and the Dock. Null if nobody can say.
    /// </summary>
    public static (int X, int Y, int Width, int Height)? WorkArea(int x, int y, float scale)
    {
        // An NSRect comes back in registers only on Arm; an Intel Mac's would need objc_msgSend_stret.
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            return null;
        }

        double height = MainHeight();
        var at = new Point { X = x / scale, Y = height - (y / scale) };

        nint screens = Send(Class("NSScreen"), Selector("screens"));
        nint count = screens == 0 ? 0 : Send(screens, Selector("count"));
        nint found = 0;
        for (nint index = 0; index < count && found == 0; index++)
        {
            nint screen = Send(screens, Selector("objectAtIndex:"), index);
            if (SendRect(screen, Selector("frame")).Contains(at))
            {
                found = screen;
            }
        }

        found = found != 0 ? found : Send(Class("NSScreen"), Selector("mainScreen"));
        if (found == 0)
        {
            return null;
        }

        Rect visible = SendRect(found, Selector("visibleFrame"));
        return (
            (int)Math.Round(visible.X * scale),
            (int)Math.Round((height - (visible.Y + visible.Height)) * scale),
            (int)Math.Round(visible.Width * scale),
            (int)Math.Round(visible.Height * scale));
    }

    /// <summary>The main display's height in points, which AppKit's coordinates and the desktop's are turned over.</summary>
    private static double MainHeight() => CGDisplayBounds(CGMainDisplayID()).Height;

    private static nint WindowOf(ulong view) => view == 0 ? 0 : Send((nint)view, Selector("window"));

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public double X;
        public double Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public double X;
        public double Y;
        public double Width;
        public double Height;

        public readonly bool Contains(Point point) =>
            point.X >= X && point.X < X + Width && point.Y >= Y && point.Y < Y + Height;
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    /// <summary>A <c>DllImport</c>, as a point is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendPoint(nint receiver, nint selector, Point point, nint argument);

    /// <summary>A <c>DllImport</c>, as a rectangle is returned by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern Rect SendRect(nint receiver, nint selector);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGEventCreate(nint source);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern Point CGEventGetLocation(nint @event);

    [LibraryImport(CoreGraphics)]
    private static partial uint CGMainDisplayID();

    /// <summary>A <c>DllImport</c>, as a point is passed by value.</summary>
    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern int CGWarpMouseCursorPosition(Point at);

    [LibraryImport(CoreGraphics)]
    private static partial int CGAssociateMouseAndMouseCursorPosition(int connected);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern Rect CGDisplayBounds(uint display);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint made);
}
