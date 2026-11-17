using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.Gui;

/// <summary>
/// What panels in windows of their own need from the platform and the engine does not give: where
/// the cursor is on the desktop and which window is under it, which window a window belongs to, the
/// keyboard given back to the main window, and how much of a monitor its taskbar leaves, which a
/// menu is kept inside.
/// </summary>
/// <remarks>
/// <para>
/// <b>Both are what Dear ImGui's own Windows backend does</b>, reimplemented rather than copied
/// (<c>backends/imgui_impl_win32.cpp</c> at <c>v1.91.6-docking</c>). It reads the cursor with
/// <c>GetCursorPos</c> in desktop coordinates while one of the application's windows has focus,
/// and the window under it with <c>WindowFromPoint</c>, which it tells the library as the viewport
/// the cursor is over (lines 337 to 372); and it makes each viewport's window <i>owned</i> by the
/// main one with <c>SetWindowLongPtr(GWLP_HWNDPARENT)</c> (lines 1141 to 1158). It takes each monitor's work
/// area from <c>GetMonitorInfo</c>'s <c>rcWork</c> (lines 447 to 457).
/// </para>
/// <para>
/// <b>Why not the engine's cursor.</b> The engine reports where the cursor is relative to the
/// window it is over, and a panel being dragged is a window being moved under the cursor: mapping
/// one onto the other needs the window's position at the moment of the event, and a position read
/// a frame later drags the window after its own shadow. The desktop's answer has no window in it.
/// </para>
/// <para>
/// <b>Why owned.</b> An owned window stays above its owner and is minimized with it. Without it,
/// clicking the main window buries every torn-off panel behind it — the one thing nobody who tears
/// a panel off wants.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static unsafe partial class Desktop
{
    /// <summary>Which field <c>SetWindowLongPtr</c> sets: for a top-level window, its owner.</summary>
    private const int OwnerField = -8;

    /// <summary>Where the cursor is on the desktop, in physical pixels, or null if nobody can say.</summary>
    public static Vector2? Cursor()
    {
        Point point;
        return GetCursorPos(&point) != 0 ? new Vector2(point.X, point.Y) : null;
    }

    /// <summary>Makes one top-level window owned by another.</summary>
    public static void Own(ulong owned, ulong owner) =>
        SetWindowLongPtrW((nint)owned, OwnerField, (nint)owner);

    /// <summary>
    /// The top-level window at a point on the desktop, in physical pixels, whoever's it is — the
    /// topmost one there that takes the pointer — or zero for none.
    /// </summary>
    public static ulong WindowAt(int x, int y)
    {
        nint found = WindowFromPoint(new Point { X = x, Y = y });
        return found == 0 ? 0 : (ulong)GetAncestor(found, RootAncestor);
    }

    /// <summary>
    /// Gives a window the keyboard, bringing it to the front: what a program already in front may do
    /// with any window of its own.
    /// </summary>
    public static void Activate(ulong window) => SetForegroundWindow((nint)window);

    /// <summary><c>GetAncestor</c>'s answer for a window's top-level one.</summary>
    private const uint RootAncestor = 2;

    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(Point point);

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint window);

    /// <summary>
    /// The work area of the monitor nearest a point on the desktop, in physical pixels: the monitor
    /// less its taskbar and what else is docked to its edges. Null if nobody can say.
    /// </summary>
    public static (int X, int Y, int Width, int Height)? WorkArea(int x, int y)
    {
        nint monitor = MonitorFromPoint(new Point { X = x, Y = y }, NearestMonitor);
        var info = new MonitorInfo { Size = sizeof(MonitorInfo) };
        if (monitor == 0 || GetMonitorInfoW(monitor, &info) == 0)
        {
            return null;
        }

        Rect work = info.Work;
        return (work.Left, work.Top, work.Right - work.Left, work.Bottom - work.Top);
    }

    /// <summary><c>MonitorFromPoint</c>'s answer for a point on no monitor: the nearest.</summary>
    private const uint NearestMonitor = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Point point, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(nint monitor, MonitorInfo* info);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetCursorPos(Point* point);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);
}
