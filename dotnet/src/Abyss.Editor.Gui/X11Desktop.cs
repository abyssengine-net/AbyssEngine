using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.Gui;

/// <summary>
/// <see cref="Desktop"/>'s answers on Linux, from Xlib: the cursor's desktop position and the window
/// under it, a panel's window kept above the editor's, returning the keyboard to the main window, and
/// each monitor's area outside its panels.
/// </summary>
/// <remarks>
/// <para>
/// The editor is an X11 client (through XWayland on a Wayland desktop), and winit exposes each window's
/// Xlib id. These calls go through the editor's own connection to the same display, since window ids
/// are the server's and the same on every connection, all on the main thread, where the frames run,
/// the only thread using the connection. Desktop coordinates are the root window's, physical pixels
/// from the screen's top left, which winit places windows and monitors in.
/// </para>
/// <para>
/// A window manager frames a window inside one of its own, so the window found under the pointer is
/// the frame; a window's top level here is its ancestor just below the root, or itself when
/// unframed. A panel is kept above as a transient window (<c>WM_TRANSIENT_FOR</c>), which window
/// managers keep above the named window and out of the taskbar, as for an application's panels.
/// </para>
/// <para>
/// Xlib's default error handler ends the process, for example for a window destroyed between being
/// named and queried. Errors on this connection are ignored; errors on another (winit's) go to the
/// handler that was there before.
/// </para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal static unsafe partial class X11Desktop
{
    private const string X11 = "libX11.so.6";

    /// <summary><c>ClientMessage</c>, an event's type.</summary>
    private const int ClientMessage = 33;

    /// <summary><c>SubstructureNotifyMask | SubstructureRedirectMask</c>: what a window manager hears a request on the root by.</summary>
    private const nint ToWindowManager = (1 << 19) | (1 << 20);

    /// <summary><c>XA_CARDINAL</c>, a property of numbers.</summary>
    private const nuint Cardinal = 6;

    private static nint s_display;
    private static bool s_opened;
    private static nint s_previous;

    /// <summary>The editor's connection to the display, opened as it is first asked for; zero where there is none.</summary>
    private static nint Display()
    {
        if (!s_opened)
        {
            s_opened = true;
            s_display = XOpenDisplay(0);
            if (s_display != 0)
            {
                s_previous = XSetErrorHandler(&Ignore);
            }
        }

        return s_display;
    }

    /// <summary>An error on the editor's connection passed over; one on another given to the handler before.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int Ignore(nint display, nint error) =>
        display == s_display || s_previous == 0
            ? 0
            : ((delegate* unmanaged[Cdecl]<nint, nint, int>)s_previous)(display, error);

    /// <summary>Where the cursor is on the desktop, in physical pixels, or null if nobody can say.</summary>
    public static Vector2? Cursor() => Pointer() is { } pointer ? pointer.At : null;

    /// <summary>Moves the cursor to a point on the desktop, in physical pixels, saying whether it was asked to.</summary>
    public static bool MoveCursor(Vector2 at)
    {
        nint display = Display();
        if (display == 0)
        {
            return false;
        }

        // From anywhere (no source window) to a point on the root, sent at once rather than with the next request.
        XWarpPointer(display, 0, XDefaultRootWindow(display), 0, 0, 0, 0, (int)MathF.Round(at.X), (int)MathF.Round(at.Y));
        XFlush(display);
        return true;
    }

    /// <summary>
    /// The top-level window the pointer is in, whoever's it is - the topmost there that takes it, as the server finds
    /// it - or zero for none: what <see cref="TopLevel"/> gives of one of the editor's.
    /// </summary>
    /// <remarks>The pointer's window rather than a point's: the pointer is the one point the editor asks about.</remarks>
    public static ulong WindowUnderPointer() => Pointer() is { } pointer ? pointer.Window : 0;

    private static (Vector2 At, ulong Window)? Pointer()
    {
        nint display = Display();
        if (display == 0)
        {
            return null;
        }

        nuint root, child;
        int x, y, inX, inY;
        uint buttons;
        return XQueryPointer(display, XDefaultRootWindow(display), &root, &child, &x, &y, &inX, &inY, &buttons) != 0
            ? (new Vector2(x, y), child)
            : null;
    }

    /// <summary>A window's top level: its ancestor just below the root, its window manager's frame; zero for none.</summary>
    public static ulong TopLevel(ulong window)
    {
        nint display = Display();
        if (display == 0 || window == 0)
        {
            return 0;
        }

        nuint root = XDefaultRootWindow(display);
        nuint at = (nuint)window;

        // Bounded, as a tree the server is changing could be read as it changes.
        for (int depth = 0; depth < 32; depth++)
        {
            nuint parent, rootOf;
            nuint* children;
            uint count;
            if (XQueryTree(display, at, &rootOf, &parent, &children, &count) == 0)
            {
                return 0;
            }

            if (children != null)
            {
                XFree(children);
            }

            if (parent == root || parent == 0)
            {
                return at;
            }

            at = parent;
        }

        return 0;
    }

    /// <summary>Keeps a panel's window above the editor's, as a transient window of it.</summary>
    public static void KeepAbove(ulong window, ulong owner)
    {
        nint display = Display();
        if (display == 0)
        {
            return;
        }

        XSetTransientForHint(display, (nuint)window, (nuint)owner);
        XFlush(display);
    }

    /// <summary>
    /// Marks a dialog's window modal (<c>_NET_WM_STATE_MODAL</c>), so the window manager keeps it above the
    /// window it is transient for (<see cref="KeepAbove"/>) and gives that one no keyboard while it is open.
    /// </summary>
    /// <remarks>
    /// The window is shown as it is made here, so its state is asked of the window manager, as a change to a
    /// window already shown is, rather than written before it is shown.
    /// </remarks>
    public static void MakeModal(ulong window)
    {
        nint display = Display();
        nuint state = display == 0 ? 0 : XInternAtom(display, "_NET_WM_STATE", 1);
        nuint modal = display == 0 ? 0 : XInternAtom(display, "_NET_WM_STATE_MODAL", 1);
        if (state == 0 || modal == 0)
        {
            return;
        }

        // Added (1), the one state, none second, asked by an application (1).
        var message = new Message
        {
            Type = ClientMessage,
            Window = (nuint)window,
            MessageType = state,
            Format = 32,
        };
        message.Data[0] = 1;
        message.Data[1] = (long)modal;
        message.Data[3] = 1;
        XSendEvent(display, XDefaultRootWindow(display), 0, ToWindowManager, &message);
        XFlush(display);
    }

    /// <summary>Gives a window the keyboard, bringing it to the front, by asking the window manager to.</summary>
    public static void Activate(ulong window)
    {
        nint display = Display();
        nuint active = display == 0 ? 0 : XInternAtom(display, "_NET_ACTIVE_WINDOW", 1);
        if (active == 0)
        {
            return;
        }

        // From an application (1), at no time in particular, with no window of its own active before.
        var message = new Message
        {
            Type = ClientMessage,
            Window = (nuint)window,
            MessageType = active,
            Format = 32,
        };
        message.Data[0] = 1;
        XSendEvent(display, XDefaultRootWindow(display), 0, ToWindowManager, &message);
        XFlush(display);
    }

    /// <summary>
    /// The part of a monitor, its corner and size in physical pixels, that the desktop's panels leave, as the window
    /// manager says of the desktop shown (<c>_NET_WORKAREA</c>); null where it says nothing.
    /// </summary>
    public static (int X, int Y, int Width, int Height)? WorkArea(int x, int y, int width, int height)
    {
        nint display = Display();
        if (display == 0)
        {
            return null;
        }

        nuint root = XDefaultRootWindow(display);
        nint[]? areas = Numbers(display, root, "_NET_WORKAREA");
        if (areas is null || areas.Length < 4)
        {
            return null;
        }

        nint[]? current = Numbers(display, root, "_NET_CURRENT_DESKTOP");
        int desktop = current is [var shown, ..] && shown >= 0 && (shown * 4) + 3 < areas.Length ? (int)shown : 0;
        int left = Math.Max(x, (int)areas[desktop * 4]);
        int top = Math.Max(y, (int)areas[(desktop * 4) + 1]);
        int right = Math.Min(x + width, (int)(areas[desktop * 4] + areas[(desktop * 4) + 2]));
        int bottom = Math.Min(y + height, (int)(areas[(desktop * 4) + 1] + areas[(desktop * 4) + 3]));
        return right > left && bottom > top ? (left, top, right - left, bottom - top) : null;
    }

    /// <summary>A property of numbers on a window, each as Xlib gives one of 32 bits, a <c>long</c>; null where it has none.</summary>
    private static nint[]? Numbers(nint display, nuint window, string name)
    {
        nuint atom = XInternAtom(display, name, 1);
        if (atom == 0)
        {
            return null;
        }

        nuint type, count, after;
        int format;
        nint* data;
        if (XGetWindowProperty(display, window, atom, 0, 1024, 0, Cardinal, &type, &format, &count, &after, &data) != 0)
        {
            return null;
        }

        try
        {
            return data == null || format != 32 ? null : new ReadOnlySpan<nint>(data, (int)count).ToArray();
        }
        finally
        {
            if (data != null)
            {
                XFree(data);
            }
        }
    }

    /// <summary>
    /// An <c>XClientMessageEvent</c> in an <c>XEvent</c>, as 64-bit Linux lays them out: 24 <c>long</c>s in all, the
    /// message's five after its type, its serial, whether it was sent, its display, its window, its type and its
    /// format.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 192)]
    private struct Message
    {
        [FieldOffset(0)]
        public int Type;

        [FieldOffset(32)]
        public nuint Window;

        [FieldOffset(40)]
        public nuint MessageType;

        [FieldOffset(48)]
        public int Format;

        [FieldOffset(56)]
        public fixed long Data[5];
    }

    [LibraryImport(X11)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X11)]
    private static partial nint XSetErrorHandler(delegate* unmanaged[Cdecl]<nint, nint, int> handler);

    [LibraryImport(X11)]
    private static partial nuint XDefaultRootWindow(nint display);

    [LibraryImport(X11)]
    private static partial int XQueryPointer(nint display, nuint window, nuint* root, nuint* child, int* rootX, int* rootY, int* windowX, int* windowY, uint* buttons);

    [LibraryImport(X11)]
    private static partial int XWarpPointer(nint display, nuint source, nuint destination, int sourceX, int sourceY, uint sourceWidth, uint sourceHeight, int x, int y);

    [LibraryImport(X11)]
    private static partial int XQueryTree(nint display, nuint window, nuint* root, nuint* parent, nuint** children, uint* count);

    [LibraryImport(X11)]
    private static partial int XFree(void* data);

    [LibraryImport(X11)]
    private static partial int XSetTransientForHint(nint display, nuint window, nuint owner);

    [LibraryImport(X11)]
    private static partial int XFlush(nint display);

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(X11)]
    private static partial int XSendEvent(nint display, nuint window, int propagate, nint mask, Message* message);

    [LibraryImport(X11)]
    private static partial int XGetWindowProperty(nint display, nuint window, nuint property, nint offset, nint length, int delete, nuint type, nuint* actualType, int* actualFormat, nuint* count, nuint* after, nint** data);
}
