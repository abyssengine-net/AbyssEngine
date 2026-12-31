using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// One of the engine's windows: the primary one, or one opened beside it.
/// </summary>
/// <remarks>
/// A number, as every id the engine hands out is: it means something only in the world that issued it
/// while that window is open, and is never written to a file.
/// </remarks>
/// <param name="Value">The engine's number for it. Zero is the primary window.</param>
[ProcessLocal]
public readonly record struct WindowId(ulong Value)
{
    /// <summary>The window the engine opened first, which the frame loop belongs to.</summary>
    public static WindowId Primary => default;

    /// <summary>Whether this is the primary window.</summary>
    public bool IsPrimary => Value == 0;
}

/// <summary>What an input method is composing in a window and has not typed yet, as <see cref="World.CompositionOf"/> says it.</summary>
/// <remarks>
/// Japanese's kana before they are made kanji, a Korean syllable before it is finished: shown at the
/// caret by whoever draws the text field, and typed once the method commits it.
/// </remarks>
/// <param name="Text">What it is so far, never empty.</param>
/// <param name="CaretStart">Where in <paramref name="Text"/> the method's caret or selection starts, in UTF-16 units; -1 where it shows none.</param>
/// <param name="CaretEnd">Where it ends: <paramref name="CaretStart"/> again for a caret; -1 where it shows none.</param>
public readonly record struct InputComposition(string Text, int CaretStart, int CaretEnd);

/// <summary>How good a recorded video's pictures are: how many bits a second they take. Mirrors <c>abyss_core::record::Quality</c>.</summary>
public enum RecordingQuality : uint
{
    /// <summary>A twentieth of a bit a pixel.</summary>
    Low = 0,

    /// <summary>A tenth of a bit a pixel: 12 million bits a second at 1920 by 1080 and 60.</summary>
    Medium = 1,

    /// <summary>A fifth of a bit a pixel.</summary>
    High = 2,
}

/// <summary>Whether a video is being recorded. Mirrors <c>abyss_core::record::State</c>.</summary>
internal enum RecordingState : uint
{
    /// <summary>None.</summary>
    Idle = 0,

    /// <summary>Pictures being kept.</summary>
    Recording = 1,

    /// <summary>Stopped, its last pictures on their way and its file being written.</summary>
    Finishing = 2,
}

/// <summary>How a window beside the primary behaves. Mirrors <c>abyss_core::window::window_flags</c>.</summary>
[Flags]
public enum WindowFlags : uint
{
    /// <summary>No frame, no taskbar button, not above everything, and no focus when it appears.</summary>
    None = 0,

    /// <summary>Take the keyboard when it appears. A panel wants this; a tooltip does not.</summary>
    FocusOnAppear = 1 << 0,

    /// <summary>Appear in the taskbar. Windows only; ignored elsewhere.</summary>
    Taskbar = 1 << 1,

    /// <summary>Stay above every ordinary window.</summary>
    Topmost = 1 << 2,

    /// <summary>Have the platform's title bar and border.</summary>
    Decorated = 1 << 3,

    /// <summary>
    /// No minimize button in that title bar: a window that belongs to another, as a torn-off panel
    /// belongs to the editor's, is minimized with it rather than on its own.
    /// </summary>
    NoMinimize = 1 << 4,
}

/// <summary>
/// The shapes the pointer can take over a window. Mirrors <c>abyss_core::window::cursor_shape</c>.
/// </summary>
/// <remarks>
/// Dear ImGui's nine, under the names CSS and Bevy give them, rather than every shape a platform has.
/// </remarks>
public enum CursorShape : uint
{
    /// <summary>The platform's ordinary arrow.</summary>
    Default = 0,

    /// <summary>Over text that can be typed into.</summary>
    Text = 1,

    /// <summary>Over something followed when clicked: a link.</summary>
    Pointer = 2,

    /// <summary>Moving something in any direction.</summary>
    Move = 3,

    /// <summary>Over something that will not take the click.</summary>
    NotAllowed = 4,

    /// <summary>On a vertical edge: the splitter between two side-by-side panels.</summary>
    ResizeEW = 5,

    /// <summary>On a horizontal edge.</summary>
    ResizeNS = 6,

    /// <summary>On a corner that resizes along the rising diagonal.</summary>
    ResizeNESW = 7,

    /// <summary>On a corner that resizes along the falling diagonal.</summary>
    ResizeNWSE = 8,
}

/// <summary>What a window is doing. Mirrors <c>abyss_core::window::state_flags</c>.</summary>
[Flags]
public enum WindowStateFlags : uint
{
    /// <summary>Nothing reported.</summary>
    None = 0,

    /// <summary>
    /// The platform's window exists. Clear for the frame or two between asking for a window and
    /// the platform making it, when the position and size reported are what was asked for.
    /// </summary>
    Created = 1 << 0,

    /// <summary>It has the keyboard.</summary>
    Focused = 1 << 1,

    /// <summary>It is minimized.</summary>
    Minimized = 1 << 2,

    /// <summary>The cursor is over it.</summary>
    Hovered = 1 << 3,

    /// <summary>
    /// The platform asked for it to close since it was last looked at (Alt+F4). Reported once, as an
    /// event: a window opened beside the primary is not closed for you.
    /// </summary>
    CloseRequested = 1 << 4,

    /// <summary>It is maximized: its place and size are its monitor's, not the ones it goes back to.</summary>
    Maximized = 1 << 5,

    /// <summary>
    /// It is full screen - a Mac's, its green button's - or going into it or coming out: its place
    /// and size are its screen's, or on their way, not the ones it goes back to.
    /// </summary>
    FullScreen = 1 << 6,
}

/// <summary>
/// A window's client area on the desktop, in physical pixels, and what it is doing.
/// </summary>
/// <remarks>
/// Laid out as <c>abyss_core::window::WindowState</c> is. The client area, not the frame, as that is where
/// drawing lands and a cursor is mapped to.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct WindowState
{
    /// <summary>Left edge, from the left of the primary monitor.</summary>
    public readonly int X;

    /// <summary>Top edge, from the top of the primary monitor.</summary>
    public readonly int Y;

    /// <summary>Width of the client area.</summary>
    public readonly uint Width;

    /// <summary>Height of the client area.</summary>
    public readonly uint Height;

    /// <summary>How many physical pixels one logical pixel is on the window's monitor.</summary>
    public readonly float Scale;

    /// <summary>What it is doing.</summary>
    public readonly WindowStateFlags Flags;

    /// <summary>Whether the platform's window exists yet.</summary>
    public bool Created => (Flags & WindowStateFlags.Created) != 0;

    /// <summary>Whether it has the keyboard.</summary>
    public bool Focused => (Flags & WindowStateFlags.Focused) != 0;

    /// <summary>Whether it is minimized.</summary>
    public bool Minimized => (Flags & WindowStateFlags.Minimized) != 0;

    /// <summary>Whether the cursor is over it.</summary>
    public bool Hovered => (Flags & WindowStateFlags.Hovered) != 0;

    /// <summary>Whether the platform asked for it to close since the last time anybody looked.</summary>
    public bool CloseRequested => (Flags & WindowStateFlags.CloseRequested) != 0;

    /// <summary>Whether it is maximized.</summary>
    public bool Maximized => (Flags & WindowStateFlags.Maximized) != 0;

    /// <summary>Whether it is full screen, or going into it or coming out.</summary>
    public bool FullScreen => (Flags & WindowStateFlags.FullScreen) != 0;
}

/// <summary>One display, in the desktop's physical pixels.</summary>
/// <remarks>
/// Laid out as <c>abyss_core::window::MonitorRow</c> is. Not <c>Monitor</c>, which C# already means
/// something else by.
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct DisplayMonitor
{
    /// <summary>Left edge, from the left of the primary monitor.</summary>
    public readonly int X;

    /// <summary>Top edge, from the top of the primary monitor.</summary>
    public readonly int Y;

    /// <summary>Width.</summary>
    public readonly uint Width;

    /// <summary>Height.</summary>
    public readonly uint Height;

    /// <summary>How many physical pixels one logical pixel is on it.</summary>
    public readonly float Scale;

    private readonly uint _primary;

    /// <summary>Whether this is the primary monitor.</summary>
    public bool IsPrimary => _primary != 0;
}

/// <summary>Windows besides the first.</summary>
/// <remarks>
/// For an editor whose panels tear off onto other monitors: the engine opens, moves, resizes, shows
/// and closes them on request, and draws what it is given, as <see cref="Paint"/> does. Everything is
/// in the desktop's physical pixels, since a window dragged between monitors has no single logical
/// size, so the caller converts with a scale it chooses. A window appears a frame after it is
/// requested, when the event loop next runs; until then <see cref="WindowStateOf"/> reports the
/// requested state without <see cref="WindowStateFlags.Created"/>.
/// </remarks>
public sealed unsafe partial class World
{
    /// <summary>Opens a window beside the primary one, hidden.</summary>
    /// <param name="x">Left edge of its client area, in physical pixels.</param>
    /// <param name="y">Top edge of its client area, in physical pixels.</param>
    /// <param name="width">Width of its client area, in physical pixels.</param>
    /// <param name="height">Height of its client area, in physical pixels.</param>
    /// <param name="flags">How it behaves.</param>
    /// <param name="background">
    /// What it is cleared to when painting is enabled, packed as a <see cref="PaintVertex"/>
    /// color is: red in the lowest byte.
    /// </param>
    /// <param name="title">What its title bar, the taskbar and Alt+Tab call it.</param>
    /// <exception cref="AbyssException">For a window with no pixels in it.</exception>
    public WindowId SpawnWindow(
        int x,
        int y,
        uint width,
        uint height,
        WindowFlags flags = WindowFlags.None,
        uint background = 0xFF00_0000,
        string? title = null)
    {
        ThrowIfDisposed();

        ulong id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_spawn(_handle, x, y, width, height, (uint)flags, background, title, &id));

        RefreshVersion();
        return new WindowId(id);
    }

    /// <summary>Closes a window opened with <see cref="SpawnWindow"/>, and everything drawing into it.</summary>
    /// <remarks>
    /// If the engine's camera was in it, the camera goes back to the primary window first; see
    /// <see cref="SetCameraWindow"/>.
    /// </remarks>
    /// <exception cref="AbyssException">For a window that is not one of those.</exception>
    public void DespawnWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_despawn(_handle, window.Value));

        RefreshVersion();
    }

    /// <summary>Moves a secondary window's top left corner, in physical pixels.</summary>
    /// <remarks>Cheap to call every frame: saying where a window already is changes nothing.</remarks>
    public void PlaceWindow(WindowId window, int x, int y)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_place(_handle, window.Value, x, y));
    }

    /// <summary>Sizes a secondary window's client area, in physical pixels.</summary>
    public void ResizeWindow(WindowId window, uint width, uint height)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_resize(_handle, window.Value, width, height));
    }

    /// <summary>Shows a secondary window, which opens hidden.</summary>
    public void ShowWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_show(_handle, window.Value));
    }

    /// <summary>Gives a secondary window the keyboard.</summary>
    public void FocusWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_focus(_handle, window.Value));
    }

    /// <summary>Changes what a window is called: the title bar, the taskbar and Alt+Tab.</summary>
    /// <remarks>
    /// The main window's too. The same title again changes nothing, so it can be said every frame. False,
    /// not an exception, where there is no such window, as <see cref="SetCursor"/>: the main window does
    /// not exist before the first frame.
    /// </remarks>
    public bool RetitleWindow(WindowId window, string title)
    {
        ThrowIfDisposed();

        int status = AbyssFfi.abyss_window_retitle(_handle, window.Value, title);

        if (status == AbyssStatus.WindowNotFound)
        {
            return false;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_retitle));
        return true;
    }

    /// <summary>Says whether the platform's request to close the main window is the caller's to answer.</summary>
    /// <remarks>
    /// Not held, the main window closes when the platform asks (its close button, Alt+F4), and the
    /// application with it. Held, it stays, and the request is reported once by <see cref="WindowStateOf"/>
    /// as <see cref="WindowState.CloseRequested"/>: an editor with unsaved work asks, then quits or not.
    /// It may be said before the main window exists.
    /// </remarks>
    public void HoldWindowClose(bool held)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_hold_close(_handle, held ? 1u : 0u));
    }

    /// <summary>What a window is doing, or null if there is no such window.</summary>
    /// <remarks>
    /// Null, not an exception, as the primary does not exist before the first frame or in a world with no
    /// windowing, and a caller asking every frame should not have to catch. <see cref="WindowStateFlags.CloseRequested"/>
    /// is reported once and then forgotten.
    /// </remarks>
    public WindowState? WindowStateOf(WindowId window)
    {
        ThrowIfDisposed();

        WindowState state;
        int status = AbyssFfi.abyss_window_state(_handle, window.Value, &state);

        if (status == AbyssStatus.WindowNotFound)
        {
            return null;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_state));
        return state;
    }

    /// <summary>Reads whether the game is in the background into <see cref="GameApplication.InBackground"/>, raising its event where that changed: the player's, once a frame.</summary>
    internal void FollowBackground()
    {
        ThrowIfDisposed();

        uint background;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_in_background(_handle, &background), nameof(AbyssFfi.abyss_in_background));
        Application.Follow(background != 0);
    }

    /// <summary>Sets the shape the pointer takes over a window.</summary>
    /// <remarks>
    /// Each window keeps its own and the platform shows the one under the pointer, so an interface spread
    /// over several windows tells each the same shape. The same shape again changes nothing, so it can be
    /// said every frame. False, not an exception, where there is no such window, as <see cref="WindowStateOf"/>
    /// returns null.
    /// </remarks>
    public bool SetCursor(WindowId window, CursorShape shape)
    {
        ThrowIfDisposed();

        int status = AbyssFfi.abyss_window_set_cursor(_handle, window.Value, (uint)shape);

        if (status == AbyssStatus.WindowNotFound)
        {
            return false;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_set_cursor));
        return true;
    }

    /// <summary>Turns the platform's input method on in a window for a text field the caller draws, or off.</summary>
    /// <remarks>
    /// <para>
    /// An input method is how Japanese, Chinese and Korean are typed: it composes what is typed until
    /// it commits it. With it on, what it composes is the caller's to show at its caret
    /// (<see cref="CompositionOf"/>), and what it commits is typed (<see cref="ReadWindowText"/>,
    /// <see cref="ReadText"/>); with it off, keys type as they are. What it offers is listed under
    /// <paramref name="caret"/>, in the window's logical pixels from its top left.
    /// </para>
    /// <para>
    /// On in one window, it is off in every other; null turns it off. A text field in a UI document
    /// turns it on for itself. False, not an exception, where there is no such window.
    /// </para>
    /// </remarks>
    public bool SetInputMethod(WindowId? window, Vector2 caret = default)
    {
        ThrowIfDisposed();

        int status = AbyssFfi.abyss_window_set_input_method(
            _handle, window?.Value ?? 0, window is null ? 0u : 1u, caret.X, caret.Y);

        if (status == AbyssStatus.WindowNotFound)
        {
            return false;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_set_input_method));
        return true;
    }

    /// <summary>What an input method is composing in a window, or null while it composes nothing there or there is no such window.</summary>
    /// <remarks>As the last <see cref="ReadWindowText"/> left it, which reads what the method did.</remarks>
    public InputComposition? CompositionOf(WindowId window)
    {
        ThrowIfDisposed();

        Span<byte> held = stackalloc byte[256];
        uint written;
        int start;
        int end;
        int status;
        fixed (byte* buffer = held)
        {
            status = AbyssFfi.abyss_window_composition(_handle, window.Value, buffer, (uint)held.Length, &written, &start, &end);
        }

        if (status == AbyssStatus.WindowNotFound)
        {
            return null;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_composition));
        if (written == 0)
        {
            return null;
        }

        // Longer than a composition usually is: asked again with room for it.
        byte[]? longer = null;
        if (written > held.Length)
        {
            longer = new byte[written];
            fixed (byte* buffer = longer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_window_composition(_handle, window.Value, buffer, written, &written, &start, &end),
                    nameof(AbyssFfi.abyss_window_composition));
            }
        }

        ReadOnlySpan<byte> utf8 = longer is null ? held[..(int)written] : longer.AsSpan(0, (int)Math.Min(written, (uint)longer.Length));
        return new InputComposition(Encoding.UTF8.GetString(utf8), Units(utf8, start), Units(utf8, end));
    }

    /// <summary>How many UTF-16 units the first <paramref name="at"/> bytes of <paramref name="utf8"/> are; -1 for none.</summary>
    private static int Units(ReadOnlySpan<byte> utf8, int at) =>
        at < 0 ? -1 : Encoding.UTF8.GetCharCount(utf8[..Math.Min(at, utf8.Length)]);

    /// <summary>The shape the pointer takes over a window, or null if there is no such window.</summary>
    public CursorShape? CursorOf(WindowId window)
    {
        ThrowIfDisposed();

        uint shape;
        int status = AbyssFfi.abyss_window_cursor(_handle, window.Value, &shape);

        if (status == AbyssStatus.WindowNotFound)
        {
            return null;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_cursor));
        return (CursorShape)shape;
    }

    /// <summary>Hides the pointer over a window and holds it there, or lets go of it where it was taken.</summary>
    /// <remarks>
    /// For a camera the mouse turns. The motion still arrives, in <see cref="InputState.MotionX"/> and
    /// <see cref="InputState.MotionY"/>. Held only while the window has focus, and inside it. Where the
    /// platform cannot hold the pointer still (X11) it is kept inside the window. Saying what is already
    /// so changes nothing: held twice, the pointer goes back to where it was taken first. False, not an
    /// exception, where there is no such window.
    /// </remarks>
    public bool CaptureCursor(WindowId window, bool captured)
    {
        ThrowIfDisposed();

        int status = AbyssFfi.abyss_window_capture_cursor(_handle, window.Value, captured ? 1u : 0u);

        if (status == AbyssStatus.WindowNotFound)
        {
            return false;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_capture_cursor));
        return true;
    }

    /// <summary>
    /// Shows or hides the pointer over one of the engine's windows, held or not: what the editor does
    /// for a game that hides it, while the pointer is over the game's picture.
    /// </summary>
    /// <returns><c>false</c> if there is no such window.</returns>
    /// <remarks>A pointer <see cref="CaptureCursor"/> holds stays hidden until it is let go. Saying what is already so changes nothing.</remarks>
    public bool ShowCursor(WindowId window, bool shown)
    {
        ThrowIfDisposed();

        int status = AbyssFfi.abyss_window_show_cursor(_handle, window.Value, shown ? 1u : 0u);
        if (status == AbyssStatus.WindowNotFound)
        {
            return false;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_show_cursor));
        return true;
    }

    /// <summary>Whether the pointer over a window is held, or null if there is no such window; see <see cref="CaptureCursor"/>.</summary>
    public bool? IsCursorCaptured(WindowId window)
    {
        ThrowIfDisposed();

        uint captured;
        int status = AbyssFfi.abyss_window_cursor_captured(_handle, window.Value, &captured);

        if (status == AbyssStatus.WindowNotFound)
        {
            return null;
        }

        AbyssFfi.ThrowIfFailed(status, nameof(AbyssFfi.abyss_window_cursor_captured));
        return captured != 0;
    }

    /// <summary>
    /// The operating system's handle for a secondary window, or null until the platform has made it.
    /// </summary>
    /// <remarks>See <see cref="WindowHandle"/> for the primary's.</remarks>
    public (WindowHandleKind Kind, ulong Handle)? HandleOf(WindowId window)
    {
        ThrowIfDisposed();

        uint kind;
        ulong handle;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_secondary_handle(_handle, window.Value, &kind, &handle));

        return kind == 0 ? null : ((WindowHandleKind)kind, handle);
    }

    /// <summary>The monitors the platform reported, the primary first. Empty on a headless world.</summary>
    public DisplayMonitor[] Monitors()
    {
        ThrowIfDisposed();
        return CallForArray<DisplayMonitor>(
            (output, capacity, written, total) => AbyssFfi.abyss_monitors(_handle, output, capacity, written, total),
            nameof(AbyssFfi.abyss_monitors));
    }

    /// <summary>
    /// Draws one frame of triangles into a secondary window, laid out across
    /// <paramref name="width"/> by <paramref name="height"/>.
    /// </summary>
    /// <remarks>
    /// <b>The size is the caller's, not the window's:</b> the frame's width and height meet the window's
    /// edges, so an interface laid out in logical units fills a window known in physical ones. See
    /// <see cref="Paint"/> for the rest.
    /// </remarks>
    /// <returns>How many triangles reached a mesh.</returns>
    public uint PaintWindow(
        WindowId window,
        ReadOnlySpan<PaintVertex> vertices,
        ReadOnlySpan<uint> indices,
        ReadOnlySpan<PaintBatch> batches,
        float width,
        float height)
    {
        ThrowIfDisposed();

        uint drawn;

        fixed (PaintVertex* vertex = vertices)
        fixed (uint* index = indices)
        fixed (PaintBatch* batch = batches)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_paint_window(
                    _handle,
                    window.Value,
                    vertex,
                    (uint)vertices.Length,
                    index,
                    (uint)indices.Length,
                    batch,
                    (uint)batches.Length,
                    width,
                    height,
                    &drawn));
        }

        RefreshVersion();
        return drawn;
    }

    /// <summary>Moves the engine's camera into a window.</summary>
    /// <remarks>
    /// Where in it is <see cref="SetCameraViewport"/>'s, in that window's physical pixels. The same window
    /// again changes nothing, so it can be said every frame. The interface in the window left starts
    /// clearing it, and the one in the window arrived in stops, as clearing would erase the scene.
    /// </remarks>
    public void SetCameraWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_set_window(_handle, window.Value));

        RefreshVersion();
    }

    /// <summary>Switches the engine's camera on or off.</summary>
    /// <remarks>
    /// Off, the scene is not drawn (Bevy does not hand the camera to the renderer) and every window's
    /// interface clears what is under it; where it points and its rectangle are kept. For a Scene panel
    /// closed or behind another tab. The same again changes nothing.
    /// </remarks>
    public void SetCameraActive(bool active)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_set_active(_handle, active ? 1u : 0u));

        RefreshVersion();
    }

    /// <summary>
    /// Draws the game's own cameras into a texture instead of a window, for an editor's Game view, which
    /// paints the texture like any other.
    /// </summary>
    /// <remarks>
    /// From the next frame every camera except the engine's own (the Scene view's) draws there, whether a
    /// scene brought it or the game spawned it. Only the render target changes, and a scene does not save
    /// it: viewport, order and active state stay the game's. The same size again changes nothing; a new
    /// size keeps the texture id.
    /// </remarks>
    /// <param name="texture">The paint texture id to draw into, as <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/> names one.</param>
    /// <param name="width">Its width in physical pixels.</param>
    /// <param name="height">Its height in physical pixels.</param>
    /// <param name="scale">Physical pixels per logical pixel, as in the window it is shown in.</param>
    /// <exception cref="AbyssException">Rendering is not enabled, or the size or scale is zero.</exception>
    public void ShowGameIn(uint texture, uint width, uint height, float scale)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_show_game(_handle, texture, width, height, scale));

        RefreshVersion();
    }

    /// <summary>
    /// Requests a screenshot of the game as the Game view draws it: <paramref name="width"/> by
    /// <paramref name="height"/> pixels (the view's own size and scale when either is zero), rendered
    /// <paramref name="supersample"/> times larger each way and scaled down; saved as a PNG at
    /// <paramref name="path"/> if given, creating its folder, and copied to the clipboard if
    /// <paramref name="copy"/>. Editor only: a game's executable is built without it.
    /// </summary>
    /// <remarks>
    /// It is taken a few frames later, at its own size once the game's interface is laid out for it, and
    /// saved on its own thread; <see cref="FinishedScreenshot"/> reports when.
    /// </remarks>
    /// <returns>The number <see cref="FinishedScreenshot"/> reports it by.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidScreenshot"/>, with the reason, when it cannot be taken: no Game view,
    /// no game camera drawing, a supersample outside 1 to 4, nowhere to save it, or a picture larger than
    /// the GPU can draw.
    /// </exception>
    internal uint TakeScreenshot(uint width, uint height, uint supersample, string? path, bool copy)
    {
        ThrowIfDisposed();

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_screenshot_take(_handle, width, height, supersample, path, copy ? 1u : 0u, &id));

        return id;
    }

    /// <summary>
    /// The oldest screenshot taken since this was last asked - its number and whether it was saved
    /// and copied as asked, the log saying why not - or null where none has been.
    /// </summary>
    internal (uint Id, bool Kept)? FinishedScreenshot()
    {
        ThrowIfDisposed();

        uint id;
        int kept;
        int taken;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_screenshot_finished(_handle, &id, &kept, &taken));

        return taken != 0 ? (id, kept != 0) : null;
    }

    /// <summary>
    /// Starts recording a video of the game as the Game view draws it, to the MP4 at
    /// <paramref name="path"/>, creating its folder, or a WebM beside it on a Linux without an MP4 encoder
    /// (<see cref="FinishedRecording"/>): <paramref name="fps"/> frames a second at
    /// <paramref name="quality"/>, with the game clock stepped one frame at a time when
    /// <paramref name="steady"/> (smooth however long a frame takes) or read as it plays otherwise, the
    /// game's sound included when <paramref name="sound"/>, and the mouse cursor drawn in where it is over
    /// the Game view, as the system shows it, when <paramref name="cursor"/>. Editor only: a game's
    /// executable is built without it.
    /// </summary>
    /// <remarks>
    /// The Game view's current size is used, so keep it until <see cref="StopRecording"/>;
    /// <see cref="FinishedRecording"/> reports when the file is written.
    /// </remarks>
    /// <returns>The number <see cref="FinishedRecording"/> reports it by.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidRecording"/>, with the reason, when it cannot record: a recording is
    /// already running, there is no Game view, the rate is unsupported, there is nowhere to write, or the
    /// platform has no encoder.
    /// </exception>
    internal uint StartRecording(string path, uint fps, RecordingQuality quality, bool steady, bool sound, bool cursor)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_record_start(_handle, path, fps, (uint)quality, steady ? 1u : 0u, sound ? 1u : 0u, cursor ? 1u : 0u, &id));

        return id;
    }

    /// <summary>Stops the video being recorded, which is written once its last pictures are in. Nothing where none is.</summary>
    internal void StopRecording()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_record_stop(_handle));
    }

    /// <summary>Whether a video is being recorded, and how many seconds of it have been kept.</summary>
    internal (RecordingState State, double Seconds) Recording()
    {
        ThrowIfDisposed();

        uint state;
        double seconds;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_record_state(_handle, &state, &seconds));
        return ((RecordingState)state, seconds);
    }

    /// <summary>
    /// The oldest video finished since this was last asked - its number, how many pictures it holds,
    /// whether it was written, the log saying why not, and where - or null where none has been.
    /// </summary>
    /// <remarks>
    /// Its path is the one <see cref="StartRecording"/> was given, or on Linux the same with
    /// <c>.webm</c> in place of its extension where the system has no MP4 encoder.
    /// </remarks>
    internal (uint Id, ulong Pictures, bool Written, string Path)? FinishedRecording()
    {
        ThrowIfDisposed();

        uint id;
        ulong pictures;
        int written;
        uint needed;
        int taken;
        byte[] room = new byte[1024];
        while (true)
        {
            fixed (byte* path = room)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_record_finished(_handle, &id, &pictures, &written, path, (uint)room.Length, &needed, &taken));
            }

            if (taken != 0)
            {
                return (id, pictures, written != 0, Encoding.UTF8.GetString(room, 0, (int)needed - 1));
            }

            if (needed <= room.Length)
            {
                return null;
            }

            room = new byte[needed];
        }
    }

    /// <summary>
    /// Has the camera of <paramref name="preview"/> draw into paint texture <paramref name="texture"/>:
    /// an editor's picture of one model, with a camera and a light of its own on a render layer
    /// nothing else is on, made the first time. See <see cref="AdoptPreview"/>.
    /// </summary>
    /// <remarks>Saying the same size again changes nothing, so a caller can say it at every frame.</remarks>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <param name="texture">The paint texture id to draw into, as <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/> names one.</param>
    /// <param name="width">Its width in physical pixels.</param>
    /// <param name="height">Its height in physical pixels.</param>
    /// <param name="scale">Physical pixels to a logical one, as the window it is shown in has it.</param>
    /// <exception cref="AbyssException">Rendering is not enabled, or the size or scale is nothing.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void ShowPreviewIn(EditorPreview preview, uint texture, uint width, uint height, float scale)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_preview_show(_handle, (uint)preview, texture, width, height, scale));

        RefreshVersion();
    }

    /// <summary>Stops the camera of <paramref name="preview"/> drawing, while nothing shows it. Nothing, if it was never shown.</summary>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void HidePreview(EditorPreview preview)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_hide(_handle, (uint)preview));
    }

    /// <summary>
    /// Makes <paramref name="root"/> and everything under it the model <paramref name="preview"/> shows, or
    /// none for zero. It becomes the engine's (not listed in the hierarchy, not kept by Play's snapshot,
    /// left alone by the Game view) and goes on that preview's render layer, so only its camera draws it
    /// and the Scene view does not pick it. The camera frames it once its meshes are there.
    /// </summary>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <param name="root">The model's root: an instance of its prefab in no scene; zero for none.</param>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void AdoptPreview(EditorPreview preview, ulong root)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_adopt(_handle, (uint)preview, root));
        RefreshVersion();
    }

    /// <summary>
    /// Turns the camera of <paramref name="preview"/> round its model: <paramref name="yaw"/> degrees
    /// round from in front, <paramref name="pitch"/> degrees above it, and <paramref name="zoom"/>
    /// times as far as it takes to see all of it.
    /// </summary>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <param name="yaw">Degrees round, from in front, towards its right.</param>
    /// <param name="pitch">Degrees above it; from -89 to 89.</param>
    /// <param name="zoom">How far, from 0.2 to 5 times as far as it takes to see it all.</param>
    /// <exception cref="AbyssException">A number outside those.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void OrbitPreview(EditorPreview preview, float yaw, float pitch, float zoom)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_orbit(_handle, (uint)preview, yaw, pitch, zoom));
    }

    /// <summary>
    /// Switches the light of <paramref name="preview"/> on or off. A preview stands in a studio, a gray
    /// room with soft lights that a metal reflects; with its light off, the studio alone lights what
    /// it shows.
    /// </summary>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <param name="on">Whether the light is on, as it starts.</param>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void LightPreview(EditorPreview preview, bool on)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_light(_handle, (uint)preview, on ? 1u : 0u));
        RefreshVersion();
    }

    /// <summary>
    /// Frames the model of <paramref name="preview"/> afresh, from its meshes' bounds as they are now,
    /// as it is framed when it is first shown: after it has changed size under the camera, say.
    /// </summary>
    /// <param name="preview">Which preview: the Inspector's, or the Package Manager's.</param>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal void ReframePreview(EditorPreview preview)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_reframe(_handle, (uint)preview));
        RefreshVersion();
    }

    /// <summary>
    /// Asks for a picture of <paramref name="root"/>, and what is under it, to be drawn and written
    /// to the PNG <paramref name="file"/>, its folder made: a material's thumbnail, of the sphere the
    /// editor drew it on. It is drawn once those asked for before it are done, apart from every
    /// scene, and is the engine's from now on; <see cref="FinishedThumbnail"/> says when it is done,
    /// after which the caller despawns it.
    /// </summary>
    /// <param name="root">The entity to draw, with what is under it.</param>
    /// <param name="file">Where its picture goes, its whole path.</param>
    /// <exception cref="AbyssException">
    /// The world does not render (<see cref="AbyssStatus.NoRenderer"/>), the entity is not there, or
    /// in a game's executable, which is built without what only the editor does
    /// (<see cref="AbyssStatus.NotInBuiltGame"/>).
    /// </exception>
    internal void TakeThumbnail(ulong root, string file)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(file);
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_thumbnail_take(_handle, root, file));
        RefreshVersion();
    }

    /// <summary>
    /// The oldest thumbnail done with since this was last asked - the entity it was drawn of and
    /// whether its picture was written, the log saying why not - or null where none has been.
    /// </summary>
    internal (ulong Root, bool Written)? FinishedThumbnail()
    {
        ThrowIfDisposed();

        ulong root;
        int written;
        int taken;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_thumbnail_finished(_handle, &root, &written, &taken));
        return taken != 0 ? (root, written != 0) : null;
    }

    /// <summary>
    /// How many of the game's own cameras are drawing: active, and not the engine's. Zero in a
    /// world that does not render; a Game view warns at zero.
    /// </summary>
    public int GameCameras()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_game_cameras(_handle, &count));

        return (int)count;
    }

    /// <summary>
    /// How many of the game's sprites none of its cameras draws: all shown ones where no 2D camera of the
    /// game's draws, as only a 2D camera draws a sprite; else none. Zero in a world that does not render.
    /// </summary>
    public int UnseenSprites()
    {
        ThrowIfDisposed();

        uint count;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_unseen_sprites(_handle, &count));

        return (int)count;
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Puts a PNG icon on the window, which is not the executable's icon a file browser shows. False
    /// before the window exists, the first frame, so a frame loop asks again next frame.
    /// </summary>
    /// <param name="path">The PNG to read.</param>
    /// <returns>Whether the window existed and took it.</returns>
    /// <exception cref="AbyssException">If the file cannot be read or decoded.</exception>
    public bool SetWindowIcon(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();

        uint applied;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_set_icon(_handle, path, &applied));

        return applied != 0;
    }

    /// <summary>
    /// Puts the executable's own icon on the window - the one a build writes into a built game -
    /// at the title bar's size and the taskbar's. Returns whether it was set: false before the
    /// window exists, so it is asked again on a later frame; elsewhere than Windows there is nothing
    /// to set, and it is true.
    /// </summary>
    /// <exception cref="AbyssException">The executable carries no icon.</exception>
    public bool SetWindowIconFromExecutable()
    {
        ThrowIfDisposed();

        uint applied;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_set_icon_from_executable(_handle, &applied));

        return applied != 0;
    }
}
