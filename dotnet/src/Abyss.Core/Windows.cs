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
public readonly record struct WindowId(ulong Value)
{
    /// <summary>The window the engine opened first, which the frame loop belongs to.</summary>
    public static WindowId Primary => default;

    /// <summary>Whether this is the primary window.</summary>
    public bool IsPrimary => Value == 0;
}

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
public enum RecordingState : uint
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
/// <para>
/// For an editor whose panels tear off onto another monitor: the engine opens, moves, sizes, shows
/// and closes them on request, and draws what it is given, as <see cref="Paint"/> does.
/// </para>
/// <para>
/// <b>Everything is in the desktop's physical pixels.</b> A window dragged between monitors has no
/// single logical size, so the caller converts on its own side with a scale it chose.
/// </para>
/// <para>
/// <b>A window appears a frame after it is asked for</b>, when the event loop next runs; until then
/// <see cref="WindowStateOf"/> reports what was asked for, without <see cref="WindowStateFlags.Created"/>.
/// </para>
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
            AbyssFfi.abyss_window_spawn(_handle, x, y, width, height, (uint)flags, background, title, &id),
            nameof(AbyssFfi.abyss_window_spawn));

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
            AbyssFfi.abyss_window_despawn(_handle, window.Value),
            nameof(AbyssFfi.abyss_window_despawn));

        RefreshVersion();
    }

    /// <summary>Moves a secondary window's top left corner, in physical pixels.</summary>
    /// <remarks>Cheap to call every frame: saying where a window already is changes nothing.</remarks>
    public void PlaceWindow(WindowId window, int x, int y)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_place(_handle, window.Value, x, y),
            nameof(AbyssFfi.abyss_window_place));
    }

    /// <summary>Sizes a secondary window's client area, in physical pixels.</summary>
    public void ResizeWindow(WindowId window, uint width, uint height)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_resize(_handle, window.Value, width, height),
            nameof(AbyssFfi.abyss_window_resize));
    }

    /// <summary>Shows a secondary window, which opens hidden.</summary>
    public void ShowWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_show(_handle, window.Value),
            nameof(AbyssFfi.abyss_window_show));
    }

    /// <summary>Gives a secondary window the keyboard.</summary>
    public void FocusWindow(WindowId window)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_window_focus(_handle, window.Value),
            nameof(AbyssFfi.abyss_window_focus));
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
            AbyssFfi.abyss_window_hold_close(_handle, held ? 1u : 0u),
            nameof(AbyssFfi.abyss_window_hold_close));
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
    /// <see cref="InputState.MotionY"/>. Where the platform cannot hold the pointer still (X11) it is kept
    /// inside the window. Saying what is already so changes nothing: held twice, the pointer goes back to
    /// where it was taken first. False, not an exception, where there is no such window.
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
            AbyssFfi.abyss_window_secondary_handle(_handle, window.Value, &kind, &handle),
            nameof(AbyssFfi.abyss_window_secondary_handle));

        return kind == 0 ? null : ((WindowHandleKind)kind, handle);
    }

    /// <summary>The monitors the platform reported, the primary first. Empty on a headless world.</summary>
    public DisplayMonitor[] Monitors()
    {
        ThrowIfDisposed();

        uint written;
        uint total;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_monitors(_handle, null, 0, &written, &total),
            nameof(AbyssFfi.abyss_monitors));

        if (total == 0)
        {
            return [];
        }

        var monitors = new DisplayMonitor[total];
        fixed (DisplayMonitor* buffer = monitors)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_monitors(_handle, buffer, total, &written, &total),
                nameof(AbyssFfi.abyss_monitors));
        }

        return written == monitors.Length ? monitors : monitors[..(int)written];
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
                    &drawn),
                nameof(AbyssFfi.abyss_paint_window));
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
            AbyssFfi.abyss_render_set_window(_handle, window.Value),
            nameof(AbyssFfi.abyss_render_set_window));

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
            AbyssFfi.abyss_render_set_active(_handle, active ? 1u : 0u),
            nameof(AbyssFfi.abyss_render_set_active));

        RefreshVersion();
    }

    /// <summary>
    /// Draws the game's own cameras into a texture instead of a window: an editor's Game view, which paints
    /// the texture like any other.
    /// </summary>
    /// <remarks>
    /// Every camera but the engine's draws there from the next frame, ones a scene brought or the game
    /// spawned; the engine's own, the Scene view's, stays. Only where each draws changes, which a scene
    /// does not keep: its viewport, order and activity stay the game's. The same size again changes
    /// nothing; a new size keeps the texture id.
    /// </remarks>
    /// <param name="texture">The paint texture id to draw into, as <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/> names one.</param>
    /// <param name="width">Its width in physical pixels.</param>
    /// <param name="height">Its height in physical pixels.</param>
    /// <param name="scale">Physical pixels to a logical one, as the window it is shown in has it.</param>
    /// <exception cref="AbyssException">Rendering is not enabled, or the size or scale is nothing.</exception>
    public void ShowGameIn(uint texture, uint width, uint height, float scale)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_render_show_game(_handle, texture, width, height, scale),
            nameof(AbyssFfi.abyss_render_show_game));

        RefreshVersion();
    }

    /// <summary>
    /// Asks for a screenshot of the game as the Game view draws it: <paramref name="width"/> by
    /// <paramref name="height"/> pixels, or the view's own size and scale where either is zero,
    /// drawn <paramref name="supersample"/> times as wide and as high and scaled down; saved as a
    /// PNG at <paramref name="path"/> where one is given, its folder made, and put on the clipboard
    /// where <paramref name="copy"/> says. The editor's alone: a game's executable is built without it.
    /// </summary>
    /// <remarks>
    /// Taken a few frames on, at a size of its own once the game's interface is laid out for it, and
    /// kept on a thread of its own; <see cref="FinishedScreenshot"/> says when.
    /// </remarks>
    /// <returns>The number <see cref="FinishedScreenshot"/> says it by.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidScreenshot"/>, saying why, where it cannot be taken: no Game
    /// view, no camera of the game's drawing, a supersample outside 1 to 4, nowhere to keep it, or a
    /// picture wider or higher than the GPU draws.
    /// </exception>
    public uint TakeScreenshot(uint width, uint height, uint supersample, string? path, bool copy)
    {
        ThrowIfDisposed();

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_screenshot_take(_handle, width, height, supersample, path, copy ? 1u : 0u, &id),
            nameof(AbyssFfi.abyss_screenshot_take));

        return id;
    }

    /// <summary>
    /// The oldest screenshot taken since this was last asked - its number and whether it was saved
    /// and copied as asked, the log saying why not - or null where none has been.
    /// </summary>
    public (uint Id, bool Kept)? FinishedScreenshot()
    {
        ThrowIfDisposed();

        uint id;
        int kept;
        int taken;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_screenshot_finished(_handle, &id, &kept, &taken),
            nameof(AbyssFfi.abyss_screenshot_finished));

        return taken != 0 ? (id, kept != 0) : null;
    }

    /// <summary>
    /// Starts recording a video of the game as the Game view draws it, into the MP4 at
    /// <paramref name="path"/>, its folder made, or a WebM beside it on a Linux with no MP4 encoder
    /// (<see cref="FinishedRecording"/>): <paramref name="fps"/> pictures a second of
    /// <paramref name="quality"/>; its clock stepped a picture at a time where <paramref name="steady"/>,
    /// so it is smooth however long a frame takes, and read as it plays where not; the game's sound
    /// kept beside where <paramref name="sound"/>. The editor's alone: a game's executable is built
    /// without it.
    /// </summary>
    /// <remarks>
    /// What the Game view draws is kept at the size it is now: keep it so until the video stops
    /// (<see cref="StopRecording"/>), which <see cref="FinishedRecording"/> says when it is written.
    /// </remarks>
    /// <returns>The number <see cref="FinishedRecording"/> says it by.</returns>
    /// <exception cref="AbyssException">
    /// <see cref="AbyssStatus.InvalidRecording"/>, saying why, where it cannot be recorded: one
    /// being recorded already, no Game view, a rate it cannot be made at, nowhere to write it, or no
    /// encoder on the platform.
    /// </exception>
    public uint StartRecording(string path, uint fps, RecordingQuality quality, bool steady, bool sound)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_record_start(_handle, path, fps, (uint)quality, steady ? 1u : 0u, sound ? 1u : 0u, &id),
            nameof(AbyssFfi.abyss_record_start));

        return id;
    }

    /// <summary>Stops the video being recorded, which is written once its last pictures are in. Nothing where none is.</summary>
    public void StopRecording()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_record_stop(_handle), nameof(AbyssFfi.abyss_record_stop));
    }

    /// <summary>Whether a video is being recorded, and how many seconds of it have been kept.</summary>
    public (RecordingState State, double Seconds) Recording()
    {
        ThrowIfDisposed();

        uint state;
        double seconds;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_record_state(_handle, &state, &seconds), nameof(AbyssFfi.abyss_record_state));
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
    public (uint Id, ulong Pictures, bool Written, string Path)? FinishedRecording()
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
                    AbyssFfi.abyss_record_finished(_handle, &id, &pictures, &written, path, (uint)room.Length, &needed, &taken),
                    nameof(AbyssFfi.abyss_record_finished));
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
    /// Has the preview's camera draw into paint texture <paramref name="texture"/>: an editor's
    /// picture of one model, with a camera and a light of its own on a render layer nothing else is
    /// on, made the first time. See <see cref="AdoptPreview"/>.
    /// </summary>
    /// <remarks>Saying the same size again changes nothing, so a caller can say it at every frame.</remarks>
    /// <param name="texture">The paint texture id to draw into, as <see cref="SetPaintTexture(uint, uint, uint, ReadOnlySpan{byte})"/> names one.</param>
    /// <param name="width">Its width in physical pixels.</param>
    /// <param name="height">Its height in physical pixels.</param>
    /// <param name="scale">Physical pixels to a logical one, as the window it is shown in has it.</param>
    /// <exception cref="AbyssException">Rendering is not enabled, or the size or scale is nothing.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void ShowPreviewIn(uint texture, uint width, uint height, float scale)
    {
        ThrowIfDisposed();

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_preview_show(_handle, texture, width, height, scale),
            nameof(AbyssFfi.abyss_preview_show));

        RefreshVersion();
    }

    /// <summary>Stops the preview's camera drawing, while nothing shows it. Nothing, if it was never shown.</summary>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void HidePreview()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_hide(_handle), nameof(AbyssFfi.abyss_preview_hide));
    }

    /// <summary>
    /// Makes <paramref name="root"/> and everything under it the model the preview shows, or none for zero.
    /// It becomes the engine's (not listed in the hierarchy, not kept by Play's snapshot, left alone by the
    /// Game view) and goes on the preview's render layer, so only the preview's camera draws it and the
    /// Scene view does not pick it. The camera frames it once its meshes are there.
    /// </summary>
    /// <param name="root">The model's root: an instance of its prefab in no scene; zero for none.</param>
    /// <exception cref="AbyssException">The entity is not there.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void AdoptPreview(ulong root)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_adopt(_handle, root), nameof(AbyssFfi.abyss_preview_adopt));
        RefreshVersion();
    }

    /// <summary>
    /// Turns the preview's camera round its model: <paramref name="yaw"/> degrees round from in
    /// front, <paramref name="pitch"/> degrees above it, and <paramref name="zoom"/> times as far as
    /// it takes to see all of it.
    /// </summary>
    /// <param name="yaw">Degrees round, from in front, towards its right.</param>
    /// <param name="pitch">Degrees above it; from -89 to 89.</param>
    /// <param name="zoom">How far, from 0.2 to 5 times as far as it takes to see it all.</param>
    /// <exception cref="AbyssException">A number outside those.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public void OrbitPreview(float yaw, float pitch, float zoom)
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_preview_orbit(_handle, yaw, pitch, zoom), nameof(AbyssFfi.abyss_preview_orbit));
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
            AbyssFfi.abyss_render_game_cameras(_handle, &count),
            nameof(AbyssFfi.abyss_render_game_cameras));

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
            AbyssFfi.abyss_render_unseen_sprites(_handle, &count),
            nameof(AbyssFfi.abyss_render_unseen_sprites));

        return (int)count;
    }
}
