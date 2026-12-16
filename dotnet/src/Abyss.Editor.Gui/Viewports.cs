using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Core;
using Abyss.DearImGui;

namespace Abyss.Editor.Gui;

/// <summary>
/// Panels in windows of their own: Dear ImGui's multi-viewport mode, with the engine as its
/// platform.
/// </summary>
/// <remarks>
/// <para>
/// With viewports on, a panel dragged past the main window's edge gets its own viewport, and the
/// library asks its platform backend, through a table of function pointers, to create, place, size,
/// show, focus and destroy a real window for it. Every entry is answered by asking the engine
/// (<see cref="World.SpawnWindow"/> and its neighbors), so the windows are ordinary Bevy windows and
/// each one's interface is painted the same way as the main one's.
/// </para>
/// <para>
/// With viewports on, the library measures every position from the desktop's corner instead of the
/// main window's. The engine uses physical pixels and the interface the main window's logical ones,
/// so the conversion is one number, the main window's scale, applied only here, as for the camera's
/// rectangle. A desktop with monitors at different scales is laid out at the main one's.
/// </para>
/// <para>
/// The table's entries are unmanaged function pointers, which cannot capture an instance, so they
/// find the runtime through a static field; Dear ImGui keeps its current context in a global for the
/// same reason, and the editor has one.
/// </para>
/// <para>
/// Nothing may be thrown through the library: an exception escaping an unmanaged callback ends the
/// process at once. Each entry catches and keeps the first failure, which is rethrown from the managed
/// call that started the library, so a window the engine refused to open is an exception with a stack
/// in the editor's frame instead of a vanished process.
/// </para>
/// </remarks>
public sealed unsafe partial class GuiRuntime
{
    /// <summary>The runtime the platform callbacks answer for.</summary>
    private static GuiRuntime? s_platform;

    /// <summary>
    /// The engine's windows made for viewports, each kept in its viewport too; see <see cref="WindowIn"/>.
    /// </summary>
    private readonly HashSet<WindowId> _made = [];

    /// <summary>What each of those was doing when this frame began.</summary>
    private readonly Dictionary<WindowId, WindowState> _states = [];

    /// <summary>Those that have been made owned by the main window; see <see cref="Desktop"/>.</summary>
    private readonly HashSet<WindowId> _owned = [];

    /// <summary>What each of those windows was last called; see <see cref="TitleOf"/>.</summary>
    private readonly Dictionary<WindowId, string> _titles = [];

    private bool _viewports;
    private uint _background;
    private WindowState? _primary;
    private bool _closeAsked;
    private float _scale = 1f;
    private Vector2 _origin;
    private Vector2 _seen = Nowhere;
    private ExceptionDispatchInfo? _failure;

    /// <summary>Where the cursor is when it is none of the editor's: further away than any monitor.</summary>
    private static readonly Vector2 Nowhere = new(float.MinValue, float.MinValue);

    /// <summary>Whether panels can be dragged into windows of their own.</summary>
    public bool ViewportsEnabled => _viewports;

    /// <summary>How many windows besides the main one panels are in right now.</summary>
    public int ViewportWindows => _made.Count;

    /// <summary>
    /// How many physical pixels one of the interface's is, for this frame.
    /// </summary>
    /// <remarks>
    /// The main window's scale, fixed at the start of the frame. Anything turning an interface
    /// rectangle into one for the engine - the game's camera, above all - multiplies by this and
    /// by nothing else.
    /// </remarks>
    public float Scale => _scale;

    /// <summary>
    /// What the main window was doing as this frame began, or null before it is made: read from here
    /// rather than asked of the world again, as every read of it hears a close request the engine
    /// says only once (see <see cref="TakeCloseRequest"/>).
    /// </summary>
    public WindowState? MainWindowState => _primary;

    /// <summary>Whether one of the editor's windows has the keyboard: the main one, or a panel's of its own.</summary>
    /// <remarks>
    /// What coming back to the editor from another program looks like from here, which is when a
    /// game's changed scripts are built. The panels' windows as they were when this frame began.
    /// </remarks>
    public bool HasFocus
    {
        get
        {
            // Asking about the main window is also hearing whether it was asked to close, which
            // is said once; see TakeCloseRequest.
            WindowState? primary = _world.WindowStateOf(WindowId.Primary);
            _closeAsked |= primary is { CloseRequested: true };
            return primary is { Focused: true } || _states.Values.Any(state => state.Focused);
        }
    }

    /// <summary>
    /// Whether the platform asked to close the main window - its close button, Alt+F4 - since this
    /// was last asked. Once per request.
    /// </summary>
    /// <remarks>
    /// Only while the world holds the main window's close (<see cref="World.HoldWindowClose"/>);
    /// otherwise it simply closes, and the editor with it. Every read of the main window's state
    /// hears it, and the engine says it only once, so each of those keeps it here until it is taken.
    /// </remarks>
    public bool TakeCloseRequest()
    {
        bool asked = _closeAsked || _world.WindowStateOf(WindowId.Primary) is { CloseRequested: true };
        _closeAsked = false;
        return asked;
    }

    /// <summary>The engine's window for one of the library's viewports.</summary>
    /// <param name="viewport">A viewport id, as <c>ImGui.GetWindowViewport().ID</c> gives it.</param>
    /// <returns>
    /// The primary window for the main viewport; the window opened for any other; null for a
    /// viewport that has no window yet, which is a panel in the frame it was torn off.
    /// </returns>
    public WindowId? WindowOf(uint viewport)
    {
        if (viewport == ImGui.GetMainViewport().ID)
        {
            return WindowId.Primary;
        }

        return WindowIn(ImGuiNative.igFindViewportByID(viewport));
    }

    /// <summary>What the window of a viewport was last called, or null if it has no window or no title yet.</summary>
    /// <param name="viewport">A viewport id, as <c>ImGui.GetWindowViewport().ID</c> gives it.</param>
    public string? TitleOf(uint viewport) =>
        WindowIn(ImGuiNative.igFindViewportByID(viewport)) is { } window && _titles.TryGetValue(window, out string? title) ? title : null;

    /// <summary>
    /// The engine's window a viewport other than the main one has, kept in the viewport itself - its
    /// <c>PlatformUserData</c> - as the library's own backends keep theirs; none for one with none yet.
    /// </summary>
    /// <remarks>
    /// <b>Not by the viewport's id</b>, which is its window's: the library hands a viewport and the
    /// platform's window it has to another window of its - a panel on its own put into a dock node of
    /// its own gives its viewport to the node - and the id changes with it, where the viewport, and
    /// what it keeps, do not.
    /// </remarks>
    private static WindowId? WindowIn(ImGuiViewport* viewport) =>
        viewport == null || IsMain(viewport) || viewport->PlatformUserData == null
            ? null
            : new WindowId((ulong)viewport->PlatformUserData);

    /// <summary>Whether panels are torn off into windows of their own here: Windows, a Mac, and Linux's X11.</summary>
    internal static bool TearsOff => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsLinux();

    /// <summary>Turns viewports on, if the options asked and the platform can.</summary>
    private void InstallViewports(GuiOptions options)
    {
        // The desktop's cursor is the one thing the engine does not give, and Windows', a Mac's and
        // X11's answers are written; see Desktop, MacDesktop and X11Desktop.
        if (!options.Viewports || !TearsOff)
        {
            return;
        }

        _viewports = true;
        s_platform = this;

        // What a window is cleared to under the interface: the interface's own background, so a
        // rounded corner or a panel still being laid out shows the color it would have anyway.
        _background = ImGui.ColorConvertFloat4ToU32(ImGui.GetStyle().Colors[(int)ImGuiCol.WindowBg]);

        ImGuiIOPtr io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.ViewportsEnable;
        io.BackendFlags |= ImGuiBackendFlags.PlatformHasViewports | ImGuiBackendFlags.RendererHasViewports;

        // A torn-off panel belongs to the editor rather than being an application of its own, so
        // it gets no taskbar button.
        io.ConfigViewportsNoTaskBarIcon = true;

        // And the platform's title bar and border, as every other window on the desktop has: the
        // platform moves the window by it, sizes it from its edges, maximizes, minimizes and snaps
        // it, the same on every platform, and the panel follows (FollowPlatform). What drags a panel
        // back into the editor is its tab, under the bar (below).
        // A menu or a tooltip hanging out of a window is still a bare one: the library leaves a
        // window that short-lived undecorated whatever this says.
        io.ConfigViewportsNoDecoration = false;

        // A panel on its own keeps its tab rather than taking a title bar of the library's, which
        // would be a second bar under the platform's: the tab is what it is dragged back into the
        // editor by, and docked beside by another, as it is in the editor's own window.
        io.ConfigDockingAlwaysTabBar = true;

        // And no edges of the library's to size it by, just inside the platform's; see
        // PlatformFrames, which takes away the corner too.
        io.ConfigWindowsResizeFromEdges = false;

        // See GuiOptions.FloatingPanelsAreWindows for what goes wrong without it.
        io.ConfigViewportsNoAutoMerge = options.FloatingPanelsAreWindows;

        ImGuiPlatformIOPtr platform = ImGui.GetPlatformIO();
        platform.Platform_CreateWindow = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, void>)&OnCreateWindow;
        platform.Platform_DestroyWindow = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, void>)&OnDestroyWindow;
        platform.Platform_ShowWindow = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, void>)&OnShowWindow;
        platform.Platform_SetWindowPos = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, Pair, void>)&OnSetWindowPos;
        platform.Platform_SetWindowSize = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, Pair, void>)&OnSetWindowSize;
        platform.Platform_SetWindowFocus = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, void>)&OnSetWindowFocus;
        platform.Platform_GetWindowFocus = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, byte>)&OnGetWindowFocus;
        platform.Platform_GetWindowMinimized = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, byte>)&OnGetWindowMinimized;
        platform.Platform_SetWindowTitle = (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, byte*, void>)&OnSetWindowTitle;

        // The two that return a pair of floats by value, which a function pointer from another
        // language cannot be relied on to do the same way C++ does. cimgui's setters install a
        // thunk that takes an out pointer instead, which is why these two go through them.
        ImGuiNative.ImGuiPlatformIO_Set_Platform_GetWindowPos(
            platform.NativePtr,
            (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, Pair*, void>)&OnGetWindowPos);
        ImGuiNative.ImGuiPlatformIO_Set_Platform_GetWindowSize(
            platform.NativePtr,
            (IntPtr)(delegate* unmanaged[Cdecl]<ImGuiViewport*, Pair*, void>)&OnGetWindowSize);

        // The library checks that the main viewport has been set up by a platform before it will
        // run with viewports on; any value that is not null says so.
        ImGuiNative.igGetMainViewport()->PlatformUserData = (void*)1;
    }

    /// <summary>
    /// Reads what every window is doing, keeps the monitor list current, and works out where the
    /// cursor is. Before <c>NewFrame</c>, which asks the platform about focus and position.
    /// </summary>
    /// <returns>The cursor, in the interface's desktop coordinates, or far away for nowhere.</returns>
    private Vector2 PrepareViewports(in InputState input, Vector2 display)
    {
        _primary = _world.WindowStateOf(WindowId.Primary);
        _closeAsked |= _primary is { CloseRequested: true };
        _scale = _primary is { Scale: > 0f } primary ? primary.Scale : 1f;
        // Where it was asked to be before the platform has made it, which the engine says then: a
        // window opened where it was last, on the second monitor say, has its panels where the
        // layout keeps them from the first frame, and not taken for windows of their own off a main
        // window at the desktop's corner.
        _origin = _primary is { } made ? new Vector2(made.X, made.Y) / _scale : Vector2.Zero;

        bool ours = _primary is { Focused: true } or { Hovered: true };

        _states.Clear();
        ImGuiPlatformIO* platform = ImGuiNative.igGetPlatformIO_Nil();
        var viewports = (ImGuiViewport**)platform->Viewports.Data;
        for (int at = 0; at < platform->Viewports.Size; at++)
        {
            ImGuiViewport* viewport = viewports[at];
            if (WindowIn(viewport) is not { } window || _world.WindowStateOf(window) is not { } state)
            {
                continue;
            }

            _states[window] = state;
            ours |= state.Focused || state.Hovered;
            FollowPlatform(viewport, window, state);

            // The close button of a panel's window, or Alt+F4 on it. What that means is the
            // library's to decide - a panel with a close button closes, one without stays - and it
            // is told the same way every platform tells it.
            if (state.CloseRequested)
            {
                viewport->PlatformRequestClose = 1;
            }

            Own(window, state);
        }

        FillMonitors(display);

        return Pointer(input, ours);
    }

    /// <summary>Where the cursor is, in the interface's desktop coordinates.</summary>
    /// <remarks>
    /// <para>
    /// With a real main window, the desktop's own answer, and only while one of the editor's
    /// windows has the keyboard or the cursor - which is when Dear ImGui's Windows backend asks
    /// too. Elsewhere the cursor is somebody else's, and a panel lit up by a cursor over another
    /// application would be wrong.
    /// </para>
    /// <para>
    /// With no real window - a headless world, which is every test - the engine's snapshot is all
    /// there is, placed at the main window's corner.
    /// </para>
    /// </remarks>
    private Vector2 Pointer(in InputState input, bool ours)
    {
        Vector2 found;
        _under = null;
        if (_primary is { Created: true } && TearsOff)
        {
            Vector2? desktop = !ours ? null
                : OperatingSystem.IsWindows() ? Desktop.Cursor()
                : OperatingSystem.IsMacOS() ? MacDesktop.Cursor(_scale)
                : OperatingSystem.IsLinux() ? X11Desktop.Cursor()
                : null;
            found = desktop is { } at ? at / _scale : Nowhere;
            _under = desktop is { } over ? ViewportAt(over) : 0;
        }
        else
        {
            found = input.CursorInWindow ? _origin + new Vector2(input.CursorX, input.CursorY) : Nowhere;
        }

        return Kept(found, ref _seen, ImGuiNative.igGetDragDropPayload() != null);
    }

    /// <summary>The viewport the pointer is over, as the platform says; null where it cannot say, and the library works it out.</summary>
    private uint? _under;

    /// <summary>
    /// Tells the library which viewport the pointer is over, as the system says (the topmost editor
    /// window under it, or none for another program's), as Dear ImGui's Windows backend does (see
    /// <see cref="Desktop"/>). Call after setting the pointer itself.
    /// </summary>
    /// <remarks>
    /// Without it the library guesses from which window last had the keyboard, so a click on a torn-off
    /// panel over the main window, while the main window has the keyboard, goes to the main window: the
    /// first click on the panel's tab does nothing, and only the second drags it. A window dragged by its
    /// tab, which the library marks as taking no input so it can see what is under it, is still reported
    /// as topmost; the library looks past it itself (Dear ImGui <c>v1.93.1-docking</c>,
    /// <c>UpdateViewportsNewFrame</c>).
    /// </remarks>
    private void FeedViewportUnderPointer(ImGuiIOPtr io)
    {
        if (_under is not { } under)
        {
            io.BackendFlags &= ~ImGuiBackendFlags.HasMouseHoveredViewport;
            return;
        }

        io.BackendFlags |= ImGuiBackendFlags.HasMouseHoveredViewport;
        io.AddMouseViewportEvent(under);
    }

    /// <summary>The viewport whose window is the topmost at a point on the desktop, in physical pixels; zero for none of the editor's.</summary>
    private uint ViewportAt(Vector2 desktop)
    {
        // X11's is the pointer's window, the one point this is asked of.
        ulong found = OperatingSystem.IsWindows()
            ? Desktop.WindowAt((int)MathF.Floor(desktop.X), (int)MathF.Floor(desktop.Y))
            : OperatingSystem.IsMacOS() ? MacDesktop.WindowAt(desktop.X, desktop.Y, _scale)
            : OperatingSystem.IsLinux() ? X11Desktop.WindowUnderPointer()
            : 0;
        if (found == 0)
        {
            return 0;
        }

        if (TopLevel(_world.WindowHandle()) == found)
        {
            return ImGui.GetMainViewport().ID;
        }

        ImGuiPlatformIO* platform = ImGuiNative.igGetPlatformIO_Nil();
        var viewports = (ImGuiViewport**)platform->Viewports.Data;
        for (int at = 0; at < platform->Viewports.Size; at++)
        {
            if (WindowIn(viewports[at]) is { } window && TopLevel(_world.HandleOf(window)) == found)
            {
                return viewports[at]->ID;
            }
        }

        return 0;
    }

    /// <summary>
    /// A window's handle as the platform's answer to which window is at a point gives it: the <c>HWND</c> itself on
    /// Windows, the number of the window an <c>NSView</c> is in on a Mac, an X11 window's frame; zero for none.
    /// </summary>
    private static ulong TopLevel((WindowHandleKind Kind, ulong Handle)? handle) => handle switch
    {
        (WindowHandleKind.Win32, ulong window) => window,
        (WindowHandleKind.AppKit, ulong view) when OperatingSystem.IsMacOS() => MacDesktop.WindowNumber(view),
        (WindowHandleKind.Xlib, ulong window) when OperatingSystem.IsLinux() => X11Desktop.TopLevel(window),
        _ => 0,
    };

    /// <summary>
    /// The cursor position the library is given: where it is found, or during a drag, where it was last
    /// seen when it is found nowhere.
    /// </summary>
    /// <remarks>
    /// A dragged item's tooltip follows the cursor, which another application can take during a row
    /// drag, above all the screen grab Win+Shift+S starts. The library places the tooltip at the cursor
    /// without clamping it to a screen (Dear ImGui <c>v1.93.1-docking</c>, <c>imgui.cpp:13100-13115</c>),
    /// so with the cursor nowhere it would open a system window of its own far off every monitor. Kept
    /// at its last position, the tooltip waits until the drag ends.
    /// </remarks>
    /// <param name="found">Where the cursor was found this frame, or <see cref="Nowhere"/>.</param>
    /// <param name="seen">Where it was last found, kept between frames.</param>
    /// <param name="dragging">Whether something is being dragged.</param>
    internal static Vector2 Kept(Vector2 found, ref Vector2 seen, bool dragging)
    {
        if (found != Nowhere)
        {
            seen = found;
            return found;
        }

        return dragging && seen != Nowhere ? seen : Nowhere;
    }

    /// <summary>
    /// Makes a window owned by the main one once both exist, or on a Mac and on X11 keeps it above it; see
    /// <see cref="Desktop"/>, <see cref="MacDesktop"/> and <see cref="X11Desktop"/>.
    /// </summary>
    private void Own(WindowId window, WindowState state)
    {
        if (!state.Created || _owned.Contains(window))
        {
            return;
        }

        if (OperatingSystem.IsWindows()
            && _world.WindowHandle() is (WindowHandleKind.Win32, ulong owner)
            && _world.HandleOf(window) is (WindowHandleKind.Win32, ulong owned))
        {
            Desktop.Own(owned, owner);
            _owned.Add(window);
        }
        else if (OperatingSystem.IsMacOS() && _world.HandleOf(window) is (WindowHandleKind.AppKit, ulong view))
        {
            MacDesktop.KeepAbove(view);
            _owned.Add(window);
        }
        else if (OperatingSystem.IsLinux()
            && _world.WindowHandle() is (WindowHandleKind.Xlib, ulong main)
            && _world.HandleOf(window) is (WindowHandleKind.Xlib, ulong panel))
        {
            X11Desktop.KeepAbove(panel, main);
            _owned.Add(window);
        }
    }

    /// <summary>
    /// Tells the library what monitors there are, which it needs before it will place a window.
    /// </summary>
    /// <remarks>
    /// Rewritten every frame because monitors come and go and there are only ever a few. With
    /// none - a headless world - the main window is described as the one monitor, which is what
    /// keeps the library's own check that it has at least one from failing a test.
    /// </remarks>
    private void FillMonitors(Vector2 display)
    {
        DisplayMonitor[] found = _world.Monitors();
        int count = Math.Max(found.Length, 1);

        ImGuiPlatformIO* platform = ImGuiNative.igGetPlatformIO_Nil();
        // Written through a mirror, because the binding declares the vector's fields read-only.
        var monitors = (Vector*)&platform->Monitors;

        // The library frees this vector itself when the context goes, with its own allocator, so
        // it is allocated with that allocator rather than by anything managed.
        if (monitors->Capacity < count)
        {
            if (monitors->Data != IntPtr.Zero)
            {
                ImGui.MemFree(monitors->Data);
            }

            monitors->Data = ImGui.MemAlloc((uint)(count * sizeof(ImGuiPlatformMonitor)));
            monitors->Capacity = count;
        }

        monitors->Size = count;
        var rows = (ImGuiPlatformMonitor*)monitors->Data;

        if (found.Length == 0)
        {
            rows[0] = new ImGuiPlatformMonitor
            {
                MainPos = _origin,
                MainSize = display,
                WorkPos = _origin,
                WorkSize = display,
                DpiScale = 1f,
            };
            return;
        }

        for (int at = 0; at < found.Length; at++)
        {
            DisplayMonitor monitor = found[at];
            Vector2 corner = new Vector2(monitor.X, monitor.Y) / _scale;
            Vector2 size = new Vector2(monitor.Width, monitor.Height) / _scale;

            // Its work area, the monitor less its taskbar, is the platform's to say, which the
            // engine does not; the library keeps a menu opened by the taskbar above it. The whole
            // monitor where nobody can, and with no real main window, whose monitors are not the
            // desktop's.
            (Vector2 workCorner, Vector2 workSize) = (corner, size);
            (int X, int Y) middle = (monitor.X + ((int)monitor.Width / 2), monitor.Y + ((int)monitor.Height / 2));
            (int X, int Y, int Width, int Height)? platformWork =
                _primary is not { Created: true } ? null
                : OperatingSystem.IsWindows() ? Desktop.WorkArea(middle.X, middle.Y)
                : OperatingSystem.IsMacOS() ? MacDesktop.WorkArea(middle.X, middle.Y, _scale)
                : OperatingSystem.IsLinux() ? X11Desktop.WorkArea(monitor.X, monitor.Y, (int)monitor.Width, (int)monitor.Height)
                : null;
            if (platformWork is { } work)
            {
                (workCorner, workSize) = (new Vector2(work.X, work.Y) / _scale, new Vector2(work.Width, work.Height) / _scale);
            }

            rows[at] = new ImGuiPlatformMonitor
            {
                MainPos = corner,
                MainSize = size,
                WorkPos = workCorner,
                WorkSize = workSize,
                DpiScale = monitor.Scale,
            };
        }
    }

    /// <summary>
    /// Lets the library create, move and destroy windows for this frame, then paints every one.
    /// After the main window's frame has been painted.
    /// </summary>
    /// <returns>How many triangles reached the windows besides the main one.</returns>
    private uint PresentViewports()
    {
        ImGui.UpdatePlatformWindows();
        Rethrow();
        HoldBehindDialog();

        uint drawn = 0;

        ImGuiPlatformIO* platform = ImGuiNative.igGetPlatformIO_Nil();
        var viewports = (ImGuiViewport**)platform->Viewports.Data;

        // From one: the first is the main viewport, which EndFrame has already painted.
        for (int at = 1; at < platform->Viewports.Size; at++)
        {
            ImGuiViewport* viewport = viewports[at];

            if ((viewport->Flags & ImGuiViewportFlags.IsMinimized) != 0 || WindowIn(viewport) is not { } window)
            {
                continue;
            }

            Flatten(new ImDrawDataPtr(viewport->DrawData));

            drawn += _world.PaintWindow(
                window,
                _vertices.AsSpan(0, _vertexCount),
                _indices.AsSpan(0, _indexCount),
                _batches.AsSpan(0, _batchCount),
                viewport->Size.X,
                viewport->Size.Y);
        }

        return drawn;
    }

    /// <summary>Closes every window panels were in. Before the context goes.</summary>
    private void RemoveViewports()
    {
        if (!_viewports)
        {
            return;
        }

        LetGo();
        ImGui.DestroyPlatformWindows();

        if (ReferenceEquals(s_platform, this))
        {
            s_platform = null;
        }

        _failure = null;
    }

    /// <summary>Rethrows the first thing a platform callback failed with, if anything did.</summary>
    private void Rethrow()
    {
        ExceptionDispatchInfo? failure = _failure;
        _failure = null;
        failure?.Throw();
    }

    // -------------------------------------------------------------------------------------------
    // A dialog's window
    // -------------------------------------------------------------------------------------------

    /// <summary>The window the dialog open now is in; see <see cref="DialogWindow"/>.</summary>
    private WindowId? _dialog;

    /// <summary>
    /// The dialog's window once it has been brought in front of the rest and given the keyboard: once per dialog,
    /// on Windows once the system shows it.
    /// </summary>
    private WindowId? _raised;

    /// <summary>The editor's windows behind the dialog open now; see <see cref="IsBehindDialog"/>.</summary>
    private readonly HashSet<WindowId> _behind = [];

    /// <summary>The windows the system was told to take no input, by their handles, to be let go of again: Windows only.</summary>
    private readonly HashSet<ulong> _disabled = [];

    /// <summary>Whether one of the windows behind the dialog had the keyboard as the last frame began.</summary>
    private bool _behindHadFocus;

    /// <summary>
    /// The window the dialog open now is in (see <see cref="Dialogs"/>), or null while none is open, or while it
    /// is drawn in the main window, where panels are not torn off.
    /// </summary>
    public WindowId? DialogWindow => _dialog;

    /// <summary>
    /// Whether a window of the editor's waits behind the dialog open now: the main window, as
    /// <see cref="WindowId.Primary"/>, and every panel's, but not a list or a tooltip the dialog itself opened.
    /// </summary>
    /// <param name="window">One of the editor's windows.</param>
    public bool IsBehindDialog(WindowId window) => _behind.Contains(window);

    /// <summary>
    /// Keeps the dialog open now above every window of the editor's and the rest behind it, as the platform's
    /// own dialogs are. After the library has made this frame's windows.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The library already takes the pointer from everything behind a dialog and dims it
    /// (<c>imgui.cpp:6434-6446</c> at <c>v1.93.1-docking</c>), but cannot stop the platform bringing a panel's
    /// window in front of the dialog's when it is clicked, or moving and sizing it by its frame. On Windows the
    /// windows behind are disabled, as a system message box disables its program's: a click on one flashes the
    /// dialog and brings it forward. A Mac and X11 have nothing like it for windows that go on drawing; there
    /// the dialog floats above the rest (<see cref="MacDesktop.KeepAboveAll"/>, <see cref="X11Desktop.MakeModal"/>)
    /// and is given the keyboard back whenever one of them takes it.
    /// </para>
    /// <para>
    /// Windows has no level for a dialog above the rest of its program's windows: each is shown in front of
    /// the others, and a torn-off panel with a frame of its own is shown frames after it was asked for, once it
    /// is where it was asked to be - in front of a dialog opened as the editor starts, such as the crash
    /// report. So every frame each window behind that is in front of the dialog is put back behind it, and the
    /// dialog is given the keyboard once the system shows it, and again whenever one behind takes it
    /// (<see cref="KeepInFront"/>).
    /// </para>
    /// <para>
    /// The dialog's window is the one whose viewport the topmost dialog owns. A list or a tooltip it opens in a
    /// window of its own is above it, and stays usable.
    /// </para>
    /// </remarks>
    private void HoldBehindDialog()
    {
        ImGuiWindow* modal = ImGuiNative.igGetTopMostAndVisiblePopupModal();
        ImGuiPlatformIO* platform = ImGuiNative.igGetPlatformIO_Nil();
        var viewports = (ImGuiViewport**)platform->Viewports.Data;

        // From one: the main viewport is no dialog's own.
        WindowId? dialog = null;
        for (int at = 1; modal != null && at < platform->Viewports.Size; at++)
        {
            if (((ImGuiViewportP*)viewports[at])->Window == modal)
            {
                dialog = WindowIn(viewports[at]);
                break;
            }
        }

        if (dialog != _dialog)
        {
            LetGo();
            _dialog = dialog;
        }

        if (dialog is not { } shown)
        {
            return;
        }

        // The library puts a window made without taking focus in front of every other as it is made
        // (imgui.cpp:7198-7202 at v1.93.1-docking), and brings a dock node's window to the front as it appears
        // (imgui.cpp:19633-19634), a dialog's open then too: panels restored in a torn-off window as the editor
        // starts would be drawn in front of the crash report, not dimmed and taking the pointer. Only what the
        // dialog opened stays in front of it.
        for (int at = 1; at < platform->Viewports.Size; at++)
        {
            ImGuiWindow* host = ((ImGuiViewportP*)viewports[at])->Window;
            if (host != null
                && host != modal
                && ImGuiNative.igIsWindowAbove(host, modal) != 0
                && ImGuiNative.igIsWindowWithinBeginStackOf(host, modal) == 0)
            {
                ImGuiNative.igBringWindowToDisplayBehind(host, modal);
            }
        }

        _behind.Clear();
        _behind.Add(WindowId.Primary);
        for (int at = 1; at < platform->Viewports.Size; at++)
        {
            ImGuiWindow* host = ((ImGuiViewportP*)viewports[at])->Window;
            if (WindowIn(viewports[at]) is { } window
                && window != shown
                && (host == null || ImGuiNative.igIsWindowAbove(host, modal) == 0))
            {
                _behind.Add(window);
            }
        }

        // Nothing is asked of the platform until the dialog's window is there to take the keyboard.
        if (State(shown) is not { Created: true } made)
        {
            return;
        }

        Own(shown, made);
        if (OperatingSystem.IsWindows())
        {
            DisableBehind();
            KeepInFront(shown);
            return;
        }

        if (_raised != shown)
        {
            _raised = shown;
            Raise(shown);
        }

        ReturnKeyboard(shown);
    }

    /// <summary>
    /// Keeps a dialog's window in front of every window behind it and with the keyboard, once the system shows
    /// it: Windows.
    /// </summary>
    /// <remarks>
    /// A dialog given the keyboard before the system shows it does not become the window a click on the
    /// disabled main window brings forward, and such a click does nothing. Given it again whenever a window
    /// behind takes it: a panel's window shown late takes it as it is shown.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    private void KeepInFront(WindowId dialog)
    {
        if (_world.HandleOf(dialog) is not (WindowHandleKind.Win32, ulong window) || !Desktop.IsShown(window))
        {
            return;
        }

        Desktop.PutBehind(window, _disabled);
        if (_raised != dialog || _disabled.Contains(Desktop.ActiveWindow()))
        {
            _raised = dialog;
            Desktop.Raise(window);
        }
    }

    /// <summary>Brings a dialog's window in front of every window of the editor's and gives it the keyboard: a Mac and X11.</summary>
    private void Raise(WindowId dialog)
    {
        if (OperatingSystem.IsMacOS() && _world.HandleOf(dialog) is (WindowHandleKind.AppKit, ulong view))
        {
            MacDesktop.KeepAboveAll(view);
            MacDesktop.Activate(view);
        }
        else if (OperatingSystem.IsLinux() && _world.HandleOf(dialog) is (WindowHandleKind.Xlib, ulong shown))
        {
            X11Desktop.MakeModal(shown);
            X11Desktop.Activate(shown);
        }
    }

    /// <summary>Disables the windows behind the dialog, and enables again any that is no longer behind it.</summary>
    /// <remarks>
    /// Whether each is disabled is asked of the system every frame rather than remembered: winit sets a window's
    /// whole style whenever one of its flags changes, as it shows the window or maximizes it (winit 0.30.13,
    /// <c>src/platform_impl/windows/window_state.rs:403-407</c>), and so enables it again. A torn-off panel's
    /// window, disabled while hidden, would be enabled as it is shown, in front of the dialog.
    /// </remarks>
    [SupportedOSPlatform("windows")]
    private void DisableBehind()
    {
        var handles = new HashSet<ulong>();
        foreach (WindowId window in _behind)
        {
            (WindowHandleKind Kind, ulong Handle)? handle = window.IsPrimary ? _world.WindowHandle() : _world.HandleOf(window);
            if (handle is (WindowHandleKind.Win32, ulong found))
            {
                handles.Add(found);
            }
        }

        foreach (ulong gone in _disabled.Except(handles).ToArray())
        {
            Desktop.Enable(gone, true);
            _disabled.Remove(gone);
        }

        foreach (ulong held in handles)
        {
            _disabled.Add(held);
            if (Desktop.IsEnabled(held))
            {
                Desktop.Enable(held, false);
            }
        }
    }

    /// <summary>Gives the dialog the keyboard back as one of the windows behind it takes it: a Mac and X11.</summary>
    private void ReturnKeyboard(WindowId dialog)
    {
        bool taken = _primary is { Focused: true }
            || _behind.Any(window => !window.IsPrimary && _states.TryGetValue(window, out WindowState state) && state.Focused);
        if (taken && !_behindHadFocus)
        {
            Raise(dialog);
        }

        _behindHadFocus = taken;
    }

    /// <summary>Lets go of the windows behind the dialog that was open: as it closes, or another takes its place.</summary>
    private void LetGo()
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (ulong held in _disabled)
            {
                Desktop.Enable(held, true);
            }
        }

        _disabled.Clear();
        _behind.Clear();
        _dialog = null;
        _raised = null;
        _behindHadFocus = false;
    }

    // -------------------------------------------------------------------------------------------
    // Following the platform
    // -------------------------------------------------------------------------------------------

    /// <summary>How many places and sizes asked of a window are remembered, for a platform a frame or two behind.</summary>
    private const int AskedKept = 8;

    // Where each panel's window was at the last frame, and where and how big the library last asked
    // it to be, in physical pixels; see FollowPlatform.
    private readonly Dictionary<WindowId, (int X, int Y, uint Width, uint Height)> _followed = [];
    private readonly Dictionary<WindowId, List<(int X, int Y)>> _askedAt = [];
    private readonly Dictionary<WindowId, List<(uint Width, uint Height)>> _askedSize = [];

    /// <summary>
    /// Tells the library a panel's window moved or resized through the system (dragged by its title bar,
    /// sized from an edge, maximized, snapped, its monitor's scale changed), so the panel follows, as a
    /// platform backend does on its window messages (Dear ImGui's Windows backend at
    /// <c>v1.93.1-docking</c>, <c>backends/imgui_impl_win32.cpp:1438-1443</c>).
    /// </summary>
    /// <remarks>
    /// Only changes the library did not request count. The window reaches the library's requested place
    /// a frame or two later, as the engine moves it, so a position or size among the last few requested is
    /// the library's own and is not reported back, which would pull a dragged panel back a frame. A window
    /// seen for the first time is compared with what it was created at: a title bar puts its client area
    /// lower than requested, and the panel is drawn where it really is. A minimized window is where the
    /// system keeps minimized windows, and is not followed there.
    /// </remarks>
    private void FollowPlatform(ImGuiViewport* viewport, WindowId window, WindowState state)
    {
        if (state.Minimized)
        {
            return;
        }

        bool seen = _followed.TryGetValue(window, out (int X, int Y, uint Width, uint Height) was);
        _followed[window] = (state.X, state.Y, state.Width, state.Height);

        bool moved = (!seen || (state.X, state.Y) != (was.X, was.Y))
            && !(_askedAt.TryGetValue(window, out List<(int X, int Y)>? at) && at.Exists(asked => Math.Abs(asked.X - state.X) <= 1 && Math.Abs(asked.Y - state.Y) <= 1));
        bool sized = (!seen || (state.Width, state.Height) != (was.Width, was.Height))
            && !(_askedSize.TryGetValue(window, out List<(uint Width, uint Height)>? sizes) && sizes.Contains((state.Width, state.Height)));

        // What was asked before is past: the window is where the platform put it.
        if (moved)
        {
            viewport->PlatformRequestMove = 1;
            _askedAt.Remove(window);
        }

        if (sized)
        {
            viewport->PlatformRequestResize = 1;
            _askedSize.Remove(window);
        }
    }

    /// <summary>Remembers a place or a size asked of a window, the last few of them.</summary>
    private static void Asked<T>(Dictionary<WindowId, List<T>> asked, WindowId window, T what)
    {
        if (!asked.TryGetValue(window, out List<T>? kept))
        {
            kept = [];
            asked[window] = kept;
        }

        kept.Add(what);
        if (kept.Count > AskedKept)
        {
            kept.RemoveAt(0);
        }
    }

    // -------------------------------------------------------------------------------------------
    // What each callback does
    // -------------------------------------------------------------------------------------------

    private void CreateWindow(ImGuiViewport* viewport)
    {
        ImGuiViewportFlags flags = viewport->Flags;
        WindowFlags wanted = WindowFlags.None;

        if ((flags & ImGuiViewportFlags.NoFocusOnAppearing) == 0)
        {
            wanted |= WindowFlags.FocusOnAppear;
        }

        if ((flags & ImGuiViewportFlags.NoTaskBarIcon) == 0)
        {
            wanted |= WindowFlags.Taskbar;
        }

        if ((flags & ImGuiViewportFlags.TopMost) != 0)
        {
            wanted |= WindowFlags.Topmost;
        }

        // And no minimize button: a panel's window is the editor's, owned by its main window and
        // minimized with it.
        if ((flags & ImGuiViewportFlags.NoDecoration) == 0)
        {
            wanted |= WindowFlags.Decorated | WindowFlags.NoMinimize;
        }

        (int x, int y) = Physical(viewport->Pos);
        (uint width, uint height) = PhysicalSize(viewport->Size);

        WindowId made = _world.SpawnWindow(x, y, width, height, wanted, _background);
        _made.Add(made);
        Asked(_askedAt, made, (x, y));
        Asked(_askedSize, made, (width, height));

        // Kept in the viewport, which is what says it has a window too; see WindowIn. An entity's
        // bits are never zero, as a window's id never is.
        viewport->PlatformUserData = (void*)made.Value;
    }

    private void DestroyWindow(ImGuiViewport* viewport)
    {
        // First, before anything that can fail. The library checks the moment this returns that
        // the platform has let go of the viewport, and ends the process if it has not - which is
        // what happened when the editor closed with a panel torn off: the frame loop had already
        // taken the world with it, closing the window threw, and these two lines, which came
        // after, were never reached. The layout was lost with it, because the library saves it
        // only once it is past this point.
        WindowId? kept = WindowIn(viewport);
        viewport->PlatformUserData = null;
        viewport->PlatformHandle = null;

        if (kept is { } window && _made.Remove(window))
        {
            // A dialog's windows behind it let go of before it closes, so the main window can take the
            // keyboard below, which a disabled window cannot.
            if (window == _dialog)
            {
                LetGo();
            }

            // The main window given the keyboard first, where this one had it: Windows gives it to
            // whatever is under the window going otherwise, another program's as often as not, and
            // the editor went behind it as a torn-off panel closed or was docked back.
            if (_states.TryGetValue(window, out WindowState was) && was.Focused)
            {
                if (OperatingSystem.IsWindows() && _world.WindowHandle() is (WindowHandleKind.Win32, ulong main))
                {
                    Desktop.Activate(main);
                }
                else if (OperatingSystem.IsMacOS() && _world.WindowHandle() is (WindowHandleKind.AppKit, ulong view))
                {
                    MacDesktop.Activate(view);
                }
                else if (OperatingSystem.IsLinux() && _world.WindowHandle() is (WindowHandleKind.Xlib, ulong editor))
                {
                    X11Desktop.Activate(editor);
                }
            }

            _states.Remove(window);
            _titles.Remove(window);
            _owned.Remove(window);
            _followed.Remove(window);
            _askedAt.Remove(window);
            _askedSize.Remove(window);
            _world.DespawnWindow(window);
        }
    }

    private Vector2 PositionOf(ImGuiViewport* viewport)
    {
        if (IsMain(viewport) || WindowIn(viewport) is not { } window)
        {
            return _origin;
        }

        return State(window) is { } state ? new Vector2(state.X, state.Y) / _scale : viewport->Pos;
    }

    private Vector2 SizeOf(ImGuiViewport* viewport)
    {
        if (IsMain(viewport) || WindowIn(viewport) is not { } window)
        {
            return ImGui.GetIO().DisplaySize;
        }

        return State(window) is { } state ? new Vector2(state.Width, state.Height) / _scale : viewport->Size;
    }

    private bool Focused(ImGuiViewport* viewport) =>
        IsMain(viewport)
            ? _primary is { Focused: true }
            : WindowIn(viewport) is { } window && State(window) is { Focused: true };

    private bool Minimized(ImGuiViewport* viewport) =>
        IsMain(viewport)
            ? _primary is { Minimized: true }
            : WindowIn(viewport) is { } window && State(window) is { Minimized: true };

    /// <summary>This frame's state for a window, or a fresh one for a window made since it began.</summary>
    private WindowState? State(WindowId window)
    {
        if (_states.TryGetValue(window, out WindowState state))
        {
            return state;
        }

        return _world.WindowStateOf(window);
    }

    /// <summary>Does something to a viewport's window, if it has one. The main viewport's is not ours to move.</summary>
    private void WithWindow(ImGuiViewport* viewport, Action<WindowId> act)
    {
        if (WindowIn(viewport) is { } window)
        {
            act(window);
        }
    }

    private static bool IsMain(ImGuiViewport* viewport) => viewport == ImGuiNative.igGetMainViewport();

    private (int X, int Y) Physical(Vector2 point) =>
        ((int)MathF.Round(point.X * _scale), (int)MathF.Round(point.Y * _scale));

    private (uint Width, uint Height) PhysicalSize(Vector2 size) =>
        ((uint)Math.Max(1f, MathF.Round(size.X * _scale)), (uint)Math.Max(1f, MathF.Round(size.Y * _scale)));

    // -------------------------------------------------------------------------------------------
    // The table itself: catch everything, hand the rest to the runtime
    // -------------------------------------------------------------------------------------------

    /// <summary>The library's own vector, as C++ lays it out: a count, a capacity and a pointer.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Vector
    {
        public int Size;
        public int Capacity;
        public IntPtr Data;
    }

    /// <summary>
    /// Two floats, as the library passes a position or a size.
    /// </summary>
    /// <remarks>
    /// A plain struct of its own rather than <see cref="Vector2"/>, which the runtime is free to
    /// treat as a vector register type: across a function pointer called from C++, the one thing
    /// that matters is that it is passed exactly as eight bytes of two floats are.
    /// </remarks>
    [StructLayout(LayoutKind.Sequential)]
    private struct Pair
    {
        public float X;
        public float Y;

        public static implicit operator Vector2(Pair pair) => new(pair.X, pair.Y);
    }

    private static void Fail(Exception error)
    {
        if (s_platform is { } gui)
        {
            gui._failure ??= ExceptionDispatchInfo.Capture(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnCreateWindow(ImGuiViewport* viewport)
    {
        try
        {
            s_platform?.CreateWindow(viewport);
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnDestroyWindow(ImGuiViewport* viewport)
    {
        try
        {
            s_platform?.DestroyWindow(viewport);
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnShowWindow(ImGuiViewport* viewport)
    {
        try
        {
            if (s_platform is { } gui)
            {
                gui.WithWindow(viewport, gui._world.ShowWindow);
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetWindowPos(ImGuiViewport* viewport, Pair position)
    {
        try
        {
            if (s_platform is { } gui)
            {
                (int x, int y) = gui.Physical(position);
                gui.WithWindow(viewport, window =>
                {
                    Asked(gui._askedAt, window, (x, y));
                    gui._world.PlaceWindow(window, x, y);
                });
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnGetWindowPos(ImGuiViewport* viewport, Pair* position)
    {
        try
        {
            Vector2 found = s_platform is { } gui ? gui.PositionOf(viewport) : Vector2.Zero;
            *position = new Pair { X = found.X, Y = found.Y };
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetWindowSize(ImGuiViewport* viewport, Pair size)
    {
        try
        {
            if (s_platform is { } gui)
            {
                (uint width, uint height) = gui.PhysicalSize(size);
                gui.WithWindow(viewport, window =>
                {
                    Asked(gui._askedSize, window, (width, height));
                    gui._world.ResizeWindow(window, width, height);
                });
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnGetWindowSize(ImGuiViewport* viewport, Pair* size)
    {
        try
        {
            Vector2 found = s_platform is { } gui ? gui.SizeOf(viewport) : Vector2.Zero;
            *size = new Pair { X = found.X, Y = found.Y };
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetWindowFocus(ImGuiViewport* viewport)
    {
        try
        {
            if (s_platform is { } gui)
            {
                gui.WithWindow(viewport, gui._world.FocusWindow);
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnGetWindowFocus(ImGuiViewport* viewport)
    {
        try
        {
            return s_platform is { } gui && gui.Focused(viewport) ? (byte)1 : (byte)0;
        }
        catch (Exception error)
        {
            Fail(error);
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte OnGetWindowMinimized(ImGuiViewport* viewport)
    {
        try
        {
            return s_platform is { } gui && gui.Minimized(viewport) ? (byte)1 : (byte)0;
        }
        catch (Exception error)
        {
            Fail(error);
            return 0;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnSetWindowTitle(ImGuiViewport* viewport, byte* title)
    {
        try
        {
            if (s_platform is { } gui)
            {
                // The panel's name without its icon: the system draws this bar, in a font that has
                // none of Phosphor's, and the library passes the name as it is drawn on the tab.
                string text = Icons.Without(Marshal.PtrToStringUTF8((IntPtr)title) ?? string.Empty);
                gui.WithWindow(viewport, window =>
                {
                    gui._world.RetitleWindow(window, text);
                    gui._titles[window] = text;
                });
            }
        }
        catch (Exception error)
        {
            Fail(error);
        }
    }
}
