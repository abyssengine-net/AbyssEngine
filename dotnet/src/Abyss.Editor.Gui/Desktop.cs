using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.Gui;

/// <summary>
/// What panels in their own windows need from the system that the engine does not give: the cursor's
/// desktop position and the window under it, window ownership, returning the keyboard to the main
/// window, and each monitor's area outside its taskbar, which menus are kept inside.
/// </summary>
/// <remarks>
/// <para>
/// This is what Dear ImGui's Windows backend does, reimplemented rather than copied
/// (<c>backends/imgui_impl_win32.cpp</c> at <c>v1.93.1-docking</c>): the cursor from <c>GetCursorPos</c>
/// in desktop coordinates while an application window has focus, the window under it from
/// <c>WindowFromPoint</c>, reported as the viewport under the cursor (lines 366 to 416); each viewport's
/// window owned by the main one through <c>SetWindowLongPtr(GWLP_HWNDPARENT)</c> (lines 1258 to 1275);
/// and each monitor's work area from <c>GetMonitorInfo</c>'s <c>rcWork</c> (lines 477 to 487).
/// </para>
/// <para>
/// The engine reports the cursor relative to the window it is over, and dragging a panel moves that
/// window under the cursor, so mapping one onto the other needs the window's position at the moment
/// of the event; a position read a frame later makes the window chase its own shadow. The desktop
/// position involves no window. An owned window stays above its owner and minimizes with it; without
/// that, clicking the main window would bury every torn-off panel behind it.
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

    /// <summary>Moves the cursor to a point on the desktop, in physical pixels, saying whether it went.</summary>
    public static bool MoveCursor(Vector2 at) =>
        SetCursorPos((int)MathF.Round(at.X), (int)MathF.Round(at.Y)) != 0;

    /// <summary>Makes one top-level window owned by another.</summary>
    public static void Own(ulong owned, ulong owner) =>
        SetWindowLongPtrW((nint)owned, OwnerField, (nint)owner);

    /// <summary>
    /// The top-level window at a point on the desktop, in physical pixels, whoever's it is - the
    /// topmost one there that takes the pointer - or zero for none.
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

    /// <summary>
    /// Lets a window take the pointer and the keyboard again, or stops it, as a system dialog does to the
    /// windows of its program behind it: a click on one held so brings the dialog forward and flashes it.
    /// </summary>
    public static void Enable(ulong window, bool enabled) => EnableWindow((nint)window, enabled ? 1 : 0);

    /// <summary><c>GetAncestor</c>'s answer for a window's top-level one.</summary>
    private const uint RootAncestor = 2;

    [LibraryImport("user32.dll")]
    private static partial nint WindowFromPoint(Point point);

    [LibraryImport("user32.dll")]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial int EnableWindow(nint window, int enable);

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
    private static partial int SetCursorPos(int x, int y);

    [LibraryImport("user32.dll")]
    private static partial nint SetWindowLongPtrW(nint window, int index, nint value);
}
