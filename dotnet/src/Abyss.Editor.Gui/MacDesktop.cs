using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.Gui;

/// <summary>
/// <see cref="Desktop"/>'s answers on a Mac, from AppKit and Core Graphics: where the cursor is on the desktop and
/// which window is under it, a panel's window kept above the editor's, the keyboard given back to the main window,
/// and how much of a screen the menu bar and the Dock leave.
/// </summary>
/// <remarks>
/// <para>
/// <b>The desktop's coordinates are winit's</b>, which the engine's windows and monitors are placed in: points from
/// the top left of the main display, the one with the menu bar, times the window's scale. AppKit's own have their
/// origin at that display's bottom left, so a point going to or coming from it is turned over that display's height.
/// </para>
/// <para>
/// <b>Kept above, not owned.</b> AppKit's nearest thing to a window owned by another is a child window, which moves
/// with its parent: a panel torn off would follow the editor's window about the desktop, as no owned window on
/// Windows does. A panel's window floats instead, as a Mac application's palettes do, above every ordinary window,
/// and is hidden while another application is in front so that it floats over none of that one's.
/// </para>
/// <para>
/// A window's handle here is its <c>NSView</c>, as the engine gives it; its window is asked of the view. All of it
/// on the main thread, which AppKit and the editor's frames share.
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
    public static void KeepAbove(ulong view)
    {
        nint window = WindowOf(view);
        if (window == 0)
        {
            return;
        }

        Send(window, Selector("setLevel:"), FloatingLevel);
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

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern Rect CGDisplayBounds(uint display);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint made);
}
