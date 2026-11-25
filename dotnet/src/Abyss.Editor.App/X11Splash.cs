using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.App;

/// <summary>
/// The splash's window on Linux: an X11 window of the editor's own, made with Xlib before the engine is loaded, on a
/// thread of its own with a connection of its own to the display. See <see cref="Splash"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>An X11 window</b>, as the editor's own are, on a Wayland desktop through XWayland (see <c>X11Desktop</c>): of a
/// visual with an alpha channel where a compositor draws the screen, so its rounded corners and its shadow are its
/// own, and without one the picture over black. Painted by <see cref="SplashLook"/> and given to the window by Cairo,
/// whose image format is the look's own, premultiplied 32-bit ARGB. Its text is laid out by Pango in the desktop's own
/// face, <c>sans-serif</c> as fontconfig has it, as Segoe UI is Windows': a game's name in any script is drawn, and a
/// line too long is cut short with an ellipsis.
/// </para>
/// <para>
/// <b>Its own taskbar button</b>: a normal window with no frame, of the editor's window class, so a desktop shows it as
/// the editor (see <see cref="DesktopEntry"/>). Escape, its close button and the taskbar's Close all stop the editor
/// opening: the window is hidden at once and <see cref="Splash"/>'s stop is called off its thread.
/// </para>
/// <para>
/// <b>It asks for the front for the editor's window</b> as it closes (<see cref="Close"/>), where it has the front to
/// give: closed first, the window manager would give it to whatever was under the splash, the Hub's window.
/// </para>
/// <para>
/// <b>Xlib, Cairo and Pango are loaded as it is made</b>, never linked: on a Linux without one, there is no splash, and
/// the editor opens as it did without one. Each call on its connection is its thread's, but the close and the stop,
/// which Xlib's own locks make safe (<c>XInitThreads</c>, called before the display is opened).
/// </para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed unsafe partial class X11Splash : IDisposable
{
    private const string X11 = "libX11.so.6";
    private const string Xrandr = "libXrandr.so.2";
    private const string Cairo = "libcairo.so.2";
    private const string Pango = "libpango-1.0.so.0";
    private const string PangoCairo = "libpangocairo-1.0.so.0";
    private const string GObject = "libgobject-2.0.so.0";

    // Event types and masks, from X11/X.h.
    private const int KeyPress = 2;
    private const int ButtonPress = 4;
    private const int ButtonRelease = 5;
    private const int MotionNotify = 6;
    private const int LeaveNotify = 8;
    private const int ClientMessage = 33;
    private const nint Events = (1 << 0) | (1 << 2) | (1 << 3) | (1 << 5) | (1 << 6) | (1 << 15);
    private const nint ToWindowManager = (1 << 19) | (1 << 20);

    // XCreateWindow's attributes given: CWBackPixel, CWBorderPixel, CWEventMask, CWColormap.
    private const nuint Given = (1 << 1) | (1 << 3) | (1 << 11) | (1 << 13);

    // Size hints given: a place the program chose, and a size it is held at; X11/Xutil.h.
    private const nint Held = 1 | 16 | 32;

    private const uint EscapeKey = 0xFF1B;
    private const uint LeftButton = 1;
    private const int TrueColor = 4;
    private const uint InputOutput = 1;
    private const int Replace = 0;
    private const nuint AtomType = 4;
    private const nuint CardinalType = 6;
    private const nuint StringType = 31;
    private const nuint WindowType = 33;
    private const int CairoArgb32 = 0;
    private const int CairoSource = 1;
    private const int PangoScale = 1024;
    private const int EllipsizeEnd = 3;
    private const int AlignCenter = 1;

    /// <summary>How often it is painted again while its bar moves, in milliseconds.</summary>
    private const int FrameMilliseconds = 33;

    /// <summary>The one shown.</summary>
    private static X11Splash? s_shown;

    private readonly Thread _thread;
    private readonly Action _stop;
    private readonly bool _visible;
    private readonly ManualResetEventSlim _made = new();
    private readonly Func<float, PngPicture?> _logo;
    private readonly Lock _lock = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

    private string _status;
    private string? _game;
    private bool _changed = true;
    private SplashLook? _look;
    private nint _display;
    private nuint _window;
    private nuint _colormap;
    private nint _image;
    private nint _target;
    private uint* _pixels;
    private uint[] _shapes = [];
    private uint[] _still = [];
    private bool _lit;
    private bool _pressed;
    private nuint _time;
    private nuint _deleteWindow;
    private ulong _successor;
    private int _gone;
    private int _stopped;

    private X11Splash(string status, string? game, Func<float, PngPicture?> logo, Action stop, bool visible)
    {
        _status = status;
        _game = game;
        _logo = logo;
        _stop = stop;
        _visible = visible;
        _thread = new Thread(Run) { IsBackground = true, Name = "splash" };
    }

    /// <summary>Whether its window was made and its events are being run.</summary>
    public bool Running { get; private set; }

    /// <summary>How big the window is, in pixels; nought until it is made.</summary>
    public int Size => _look?.Size ?? 0;

    /// <summary>The window's pixels as last presented, premultiplied, for a test to read; empty before the first.</summary>
    internal uint[] Presented { get; private set; } = [];

    /// <summary>
    /// Makes the window on a thread of its own and shows it — or not, for a test — and waits until it is up; null where
    /// it could not be made, which leaves the editor opening as it did before.
    /// </summary>
    /// <param name="status">What the editor is doing.</param>
    /// <param name="game">The game being opened, or null.</param>
    /// <param name="logo">The logo for a scale, the screen's pixels for each of the design's.</param>
    /// <param name="stop">What stopping it does: stops the editor opening. Called once, off its thread.</param>
    /// <param name="visible">Whether it is shown.</param>
    public static X11Splash? Open(string status, string? game, Func<float, PngPicture?> logo, Action stop, bool visible = true)
    {
        if (s_shown is not null)
        {
            return null;
        }

        var splash = new X11Splash(status, game, logo, stop, visible);
        s_shown = splash;
        splash._thread.Start();
        splash._made.Wait(TimeSpan.FromSeconds(5));
        if (!splash.Running)
        {
            s_shown = null;
            return null;
        }

        return splash;
    }

    /// <summary>
    /// The splash's picture as its window is given it, painted with no window: <paramref name="shapes"/>, its text
    /// drawn by Pango, its bar at its start and its close button lit or not; for a test.
    /// </summary>
    internal static uint[] Painted(SplashLook look, uint[] shapes, string status, string? game, bool lit)
    {
        int size = look.Size;
        uint[] pixels = [.. shapes];
        fixed (uint* drawn = pixels)
        {
            nint image = cairo_image_surface_create_for_data((byte*)drawn, CairoArgb32, size, size, size * 4);
            try
            {
                if (cairo_surface_status(image) != 0)
                {
                    throw new InvalidOperationException("the splash's picture could not be made");
                }

                Write(image, look.Lines(Abyss.Core.EngineVersion.Current, status, game));
            }
            finally
            {
                cairo_surface_destroy(image);
            }
        }

        look.PaintMoving(pixels, 0, lit);
        return pixels;
    }

    /// <summary>Says what the editor is doing now, and which game, where it is known now; painted at the next frame.</summary>
    public void Say(string status, string? game)
    {
        lock (_lock)
        {
            _status = status;
            _game = game ?? _game;
            _changed = true;
        }
    }

    /// <summary>Closes it and waits for its thread to end.</summary>
    public void Dispose() => Close(0);

    /// <summary>
    /// Closes it, asking for the front for <paramref name="successor"/> first where it has it — the editor's window,
    /// come up — and waits for its thread to end.
    /// </summary>
    /// <param name="successor">The window that takes its place, its Xlib id, or nought for none.</param>
    public void Close(ulong successor)
    {
        _successor = successor;
        Volatile.Write(ref _gone, 1);
        if (_thread.IsAlive && Thread.CurrentThread != _thread)
        {
            _thread.Join(TimeSpan.FromSeconds(2));
        }

        _made.Dispose();
    }

    /// <summary>Hides it and stops the editor opening, once: Escape, its close button, the taskbar's Close.</summary>
    internal void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        if (_window != 0)
        {
            XUnmapWindow(_display, _window);
            XFlush(_display);
        }

        ThreadPool.QueueUserWorkItem(_ => _stop());
    }

    /// <summary>The window's thread: makes it, runs its events until it is closed, and lets go of what it made.</summary>
    private void Run()
    {
        try
        {
            Make();
        }
        catch (Exception failed) when (failed is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            Running = false;
        }
        finally
        {
            _made.Set();
        }

        if (Running)
        {
            Loop();
        }

        Release();
        Running = false;
        s_shown = null;
    }

    /// <summary>Makes its window in the middle of the primary monitor at the desktop's scale, paints it and shows it.</summary>
    private void Make()
    {
        if (XInitThreads() == 0)
        {
            throw new InvalidOperationException("Xlib cannot be called from more than one thread");
        }

        _display = XOpenDisplay(0);
        if (_display == 0)
        {
            throw new InvalidOperationException("there is no display");
        }

        int screen = XDefaultScreen(_display);
        nuint root = XRootWindow(_display, screen);
        float scale = Scale(_display);
        _look = new SplashLook(scale, _logo(scale));
        int size = _look.Size;
        (int x, int y) = Middle(_display, root, screen, size);

        // A visual with alpha where a compositor draws it, so what is round the square is see-through; the screen's
        // own otherwise, which Cairo gives the picture without its alpha, as if over black.
        nint visual = XDefaultVisual(_display, screen);
        int depth = XDefaultDepth(_display, screen);
        nuint colormap = XDefaultColormap(_display, screen);
        VisualInfo alpha;
        if (XGetSelectionOwner(_display, Atom($"_NET_WM_CM_S{screen.ToString(CultureInfo.InvariantCulture)}")) != 0
            && XMatchVisualInfo(_display, screen, 32, TrueColor, &alpha) != 0)
        {
            visual = alpha.Visual;
            depth = 32;
            _colormap = XCreateColormap(_display, root, visual, 0);
            colormap = _colormap;
        }

        var attributes = new WindowAttributes { Colormap = colormap, EventMask = Events };
        _window = XCreateWindow(_display, root, x, y, (uint)size, (uint)size, 0, depth, InputOutput, visual, Given, &attributes);
        if (_window == 0)
        {
            throw new InvalidOperationException("the splash's window could not be made");
        }

        Describe(x, y, size);

        _pixels = (uint*)NativeMemory.AllocZeroed((nuint)size * (nuint)size, sizeof(uint));
        _image = cairo_image_surface_create_for_data((byte*)_pixels, CairoArgb32, size, size, size * 4);
        _target = cairo_xlib_surface_create(_display, _window, visual, size, size);
        if (cairo_surface_status(_image) != 0 || cairo_surface_status(_target) != 0)
        {
            throw new InvalidOperationException("the splash's picture could not be made");
        }

        _shapes = new uint[size * size];
        _look.PaintStill(_shapes);
        _still = new uint[size * size];

        Running = true;
        Present();
        if (_visible)
        {
            XMapWindow(_display, _window);
        }

        XFlush(_display);
    }

    /// <summary>
    /// What a window manager is told of the window: its name, the editor's window class, the process it is of, no frame,
    /// its place and its size held, a normal window's type, Close asked of it rather than done, and the logo as its icon.
    /// </summary>
    private void Describe(int x, int y, int size)
    {
        XStoreName(_display, _window, "AbyssEngine");
        Property("_NET_WM_NAME", Atom("UTF8_STRING"), 8, "AbyssEngine"u8);

        fixed (byte* name = "AbyssEditor\0"u8)
        {
            var hint = new ClassHint { Name = name, Class = name };
            XSetClassHint(_display, _window, &hint);
        }

        // A window's process is believed only with the machine it runs on (the EWMH's _NET_WM_PID).
        Property("WM_CLIENT_MACHINE", StringType, 8, System.Text.Encoding.UTF8.GetBytes(Environment.MachineName));
        nuint process = (nuint)Environment.ProcessId;
        Property("_NET_WM_PID", CardinalType, 32, new ReadOnlySpan<byte>(&process, sizeof(nuint)));

        // Motif's hints, which window managers read for a window that asks for no frame: flags, functions, decorations.
        nuint* motif = stackalloc nuint[5] { 2, 0, 0, 0, 0 };
        Property("_MOTIF_WM_HINTS", Atom("_MOTIF_WM_HINTS"), 32, new ReadOnlySpan<byte>(motif, 5 * sizeof(nuint)));
        nuint normal = Atom("_NET_WM_WINDOW_TYPE_NORMAL");
        Property("_NET_WM_WINDOW_TYPE", AtomType, 32, new ReadOnlySpan<byte>(&normal, sizeof(nuint)));

        var hints = new SizeHints { Flags = Held, X = x, Y = y, Width = size, Height = size, MinWidth = size, MinHeight = size, MaxWidth = size, MaxHeight = size };
        XSetWMNormalHints(_display, _window, &hints);

        nuint delete = Atom("WM_DELETE_WINDOW");
        _deleteWindow = delete;
        XSetWMProtocols(_display, _window, &delete, 1);

        if (_logo(1f) is { } logo)
        {
            // _NET_WM_ICON: its width, its height and its pixels as ARGB, not premultiplied, each in a long.
            var icon = new nuint[2 + (logo.Width * logo.Height)];
            icon[0] = (nuint)logo.Width;
            icon[1] = (nuint)logo.Height;
            for (int at = 0; at < logo.Width * logo.Height; at++)
            {
                ReadOnlySpan<byte> rgba = logo.Rgba.AsSpan(at * 4, 4);
                icon[2 + at] = ((nuint)rgba[3] << 24) | ((nuint)rgba[0] << 16) | ((nuint)rgba[1] << 8) | rgba[2];
            }

            Property("_NET_WM_ICON", CardinalType, 32, MemoryMarshal.AsBytes(icon.AsSpan()));
        }
    }

    /// <summary>Runs the window's events and paints it each frame until it is closed, then asks for the front for its successor.</summary>
    private void Loop()
    {
        nint* happened = stackalloc nint[24];
        while (Volatile.Read(ref _gone) == 0)
        {
            while (XPending(_display) > 0)
            {
                XNextEvent(_display, happened);
                Handle(happened);
            }

            Present();
            XFlush(_display);
            Thread.Sleep(FrameMilliseconds);
        }

        if (_successor != 0 && Active() == _window)
        {
            var message = new Message
            {
                Type = ClientMessage,
                Window = (nuint)_successor,
                MessageType = Atom("_NET_ACTIVE_WINDOW"),
                Format = 32,
            };

            // From an application, at the time of the last thing the person did to it, the window it has now.
            message.Data[0] = 1;
            message.Data[1] = (long)_time;
            message.Data[2] = (long)_window;
            XSendEvent(_display, XDefaultRootWindow(_display), 0, ToWindowManager, &message);
            XFlush(_display);
        }
    }

    /// <summary>One event: the close button lit under the pointer and clicked, Escape, and the taskbar's Close.</summary>
    /// <param name="happened">An <c>XEvent</c>, as 64-bit Linux lays it out: its type first, a key's or a button's time, place and which after.</param>
    private void Handle(nint* happened)
    {
        int type = *(int*)happened;
        float x = *(int*)((byte*)happened + 64);
        float y = *(int*)((byte*)happened + 68);
        switch (type)
        {
            case KeyPress:
                _time = *(nuint*)((byte*)happened + 56);
                if (XLookupKeysym(happened, 0) == EscapeKey)
                {
                    Stop();
                }

                break;

            case ButtonPress when *(uint*)((byte*)happened + 84) == LeftButton:
                _time = *(nuint*)((byte*)happened + 56);
                _pressed = _look?.OnClose(x, y) ?? false;
                break;

            case ButtonRelease when *(uint*)((byte*)happened + 84) == LeftButton:
                if (_pressed && (_look?.OnClose(x, y) ?? false))
                {
                    Stop();
                }

                _pressed = false;
                break;

            case MotionNotify:
                _lit = _look?.OnClose(x, y) ?? false;
                break;

            case LeaveNotify:
                _lit = false;
                _pressed = false;
                break;

            case ClientMessage when (nuint)((Message*)happened)->Data[0] == _deleteWindow:
                Stop();
                break;
        }
    }

    /// <summary>Paints it as it is now and gives the window its pixels: its text again where it changed, its bar where its light is now.</summary>
    private void Present()
    {
        if (_look is not { } look || _pixels is null)
        {
            return;
        }

        var pixels = new Span<uint>(_pixels, look.Size * look.Size);

        bool changed;
        string status;
        string? game;
        lock (_lock)
        {
            changed = _changed;
            _changed = false;
            status = _status;
            game = _game;
        }

        if (changed)
        {
            _shapes.CopyTo(pixels);
            cairo_surface_mark_dirty(_image);
            Write(_image, look.Lines(Abyss.Core.EngineVersion.Current, status, game));
            pixels.CopyTo(_still);
        }

        _still.CopyTo(pixels);
        look.PaintMoving(pixels, _clock.Elapsed.TotalSeconds, _lit);
        cairo_surface_mark_dirty(_image);
        Presented = pixels.ToArray();

        nint context = cairo_create(_target);
        cairo_set_operator(context, CairoSource);
        cairo_set_source_surface(context, _image, 0, 0);
        cairo_paint(context);
        cairo_destroy(context);
        cairo_surface_flush(_target);
    }

    /// <summary>Draws each of <paramref name="lines"/> into <paramref name="image"/>, centered in its box, cut short with an ellipsis where it does not fit.</summary>
    private static void Write(nint image, IEnumerable<SplashLine> lines)
    {
        nint context = cairo_create(image);
        try
        {
            foreach (SplashLine line in lines)
            {
                nint layout = pango_cairo_create_layout(context);
                nint face = pango_font_description_new();
                try
                {
                    pango_font_description_set_family(face, "sans-serif");
                    pango_font_description_set_absolute_size(face, line.Size * (double)PangoScale);
                    pango_font_description_set_weight(face, line.Bold ? 600 : 400);
                    pango_layout_set_font_description(layout, face);
                    pango_layout_set_text(layout, line.Text, -1);
                    pango_layout_set_single_paragraph_mode(layout, 1);
                    pango_layout_set_width(layout, line.Width * PangoScale);
                    pango_layout_set_ellipsize(layout, EllipsizeEnd);
                    pango_layout_set_alignment(layout, AlignCenter);

                    int width;
                    int height;
                    pango_layout_get_pixel_size(layout, &width, &height);
                    cairo_save(context);
                    cairo_rectangle(context, line.Left, line.Top, line.Width, line.Height);
                    cairo_clip(context);
                    cairo_set_source_rgb(context, ((line.Color >> 16) & 0xFF) / 255.0, ((line.Color >> 8) & 0xFF) / 255.0, (line.Color & 0xFF) / 255.0);
                    cairo_move_to(context, line.Left, line.Top + ((line.Height - height) / 2.0));
                    pango_cairo_show_layout(context, layout);
                    cairo_restore(context);
                }
                finally
                {
                    pango_font_description_free(face);
                    g_object_unref(layout);
                }
            }
        }
        finally
        {
            cairo_destroy(context);
        }

        cairo_surface_flush(image);
    }

    /// <summary>The screen's pixels for each of the design's: the desktop's <c>Xft.dpi</c> over 96, as a desktop scaled says it; one where it says none.</summary>
    private static float Scale(nint display)
    {
        nint said = XGetDefault(display, "Xft", "dpi");
        return said != 0
            && float.TryParse(Marshal.PtrToStringUTF8(said), NumberStyles.Float, CultureInfo.InvariantCulture, out float dpi)
            && dpi > 0
            ? dpi / 96f
            : 1f;
    }

    /// <summary>Where a window <paramref name="size"/> pixels a side goes to be in the middle of the primary monitor, or of the screen where none is known.</summary>
    private static (int X, int Y) Middle(nint display, nuint root, int screen, int size)
    {
        (int left, int top, int width, int height) = (0, 0, XDisplayWidth(display, screen), XDisplayHeight(display, screen));
        try
        {
            int count;
            MonitorInfo* monitors = XRRGetMonitors(display, root, 1, &count);
            if (monitors is not null)
            {
                for (int at = 0; at < count; at++)
                {
                    if (at == 0 || monitors[at].Primary != 0)
                    {
                        (left, top, width, height) = (monitors[at].X, monitors[at].Y, monitors[at].Width, monitors[at].Height);
                    }
                }

                XRRFreeMonitors(monitors);
            }
        }
        catch (Exception unread) when (unread is DllNotFoundException or EntryPointNotFoundException)
        {
            // The screen's middle, then: one monitor's on most.
        }

        return (left + ((width - size) / 2), top + ((height - size) / 2));
    }

    /// <summary>The window the window manager says has the front: the root's <c>_NET_ACTIVE_WINDOW</c>, or nought.</summary>
    private nuint Active()
    {
        nuint type;
        int format;
        nuint count;
        nuint after;
        nint* data = null;
        nuint active = 0;
        if (XGetWindowProperty(_display, XDefaultRootWindow(_display), Atom("_NET_ACTIVE_WINDOW"), 0, 1, 0, WindowType, &type, &format, &count, &after, &data) == 0
            && data is not null)
        {
            if (count > 0)
            {
                active = (nuint)data[0];
            }

            XFree(data);
        }

        return active;
    }

    private nuint Atom(string name) => XInternAtom(_display, name, 0);

    private void Property(string name, nuint type, int format, ReadOnlySpan<byte> value)
    {
        int elements = value.Length / (format == 32 ? sizeof(nuint) : 1);
        fixed (byte* bytes = value)
        {
            XChangeProperty(_display, _window, Atom(name), type, format, Replace, bytes, elements);
        }
    }

    /// <summary>Lets go of what it made: its pictures, its window, its colors and its connection.</summary>
    private void Release()
    {
        if (_target != 0)
        {
            cairo_surface_destroy(_target);
            _target = 0;
        }

        if (_image != 0)
        {
            cairo_surface_destroy(_image);
            _image = 0;
        }

        if (_pixels is not null)
        {
            NativeMemory.Free(_pixels);
            _pixels = null;
        }

        if (_display == 0)
        {
            return;
        }

        if (_window != 0)
        {
            XDestroyWindow(_display, _window);
            _window = 0;
        }

        if (_colormap != 0)
        {
            XFreeColormap(_display, _colormap);
            _colormap = 0;
        }

        XCloseDisplay(_display);
        _display = 0;
    }

    /// <summary><c>XSetWindowAttributes</c>, as 64-bit Linux lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowAttributes
    {
        public nuint BackgroundPixmap;
        public nuint BackgroundPixel;
        public nuint BorderPixmap;
        public nuint BorderPixel;
        public int BitGravity;
        public int WindowGravity;
        public int BackingStore;
        public nuint BackingPlanes;
        public nuint BackingPixel;
        public int SaveUnder;
        public nint EventMask;
        public nint DoNotPropagateMask;
        public int OverrideRedirect;
        public nuint Colormap;
        public nuint Cursor;
    }

    /// <summary><c>XVisualInfo</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct VisualInfo
    {
        public nint Visual;
        public nuint VisualId;
        public int Screen;
        public int Depth;
        public int Class;
        public nuint RedMask;
        public nuint GreenMask;
        public nuint BlueMask;
        public int ColormapSize;
        public int BitsPerRgb;
    }

    /// <summary><c>XClassHint</c>: a window's instance and class names, <c>WM_CLASS</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ClassHint
    {
        public byte* Name;
        public byte* Class;
    }

    /// <summary><c>XSizeHints</c>, as 64-bit Linux lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct SizeHints
    {
        public nint Flags;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int MinWidth;
        public int MinHeight;
        public int MaxWidth;
        public int MaxHeight;
        public int WidthStep;
        public int HeightStep;
        public int MinAspectX;
        public int MinAspectY;
        public int MaxAspectX;
        public int MaxAspectY;
        public int BaseWidth;
        public int BaseHeight;
        public int Gravity;
    }

    /// <summary><c>XRRMonitorInfo</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public nuint Name;
        public int Primary;
        public int Automatic;
        public int Outputs;
        public int X;
        public int Y;
        public int Width;
        public int Height;
        public int WidthMillimeters;
        public int HeightMillimeters;
        public nint OutputList;
    }

    /// <summary>
    /// An <c>XClientMessageEvent</c> in an <c>XEvent</c>, as 64-bit Linux lays them out: 24 <c>long</c>s in all, the
    /// message's five after its type, its serial, whether it was sent, its display, its window, its type and its format.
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
    private static partial int XInitThreads();

    [LibraryImport(X11)]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport(X11)]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport(X11)]
    private static partial int XDefaultScreen(nint display);

    [LibraryImport(X11)]
    private static partial nuint XRootWindow(nint display, int screen);

    [LibraryImport(X11)]
    private static partial nuint XDefaultRootWindow(nint display);

    [LibraryImport(X11)]
    private static partial nint XDefaultVisual(nint display, int screen);

    [LibraryImport(X11)]
    private static partial int XDefaultDepth(nint display, int screen);

    [LibraryImport(X11)]
    private static partial nuint XDefaultColormap(nint display, int screen);

    [LibraryImport(X11)]
    private static partial int XDisplayWidth(nint display, int screen);

    [LibraryImport(X11)]
    private static partial int XDisplayHeight(nint display, int screen);

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XGetDefault(nint display, string program, string option);

    [LibraryImport(X11)]
    private static partial nuint XGetSelectionOwner(nint display, nuint selection);

    [LibraryImport(X11)]
    private static partial int XMatchVisualInfo(nint display, int screen, int depth, int type, VisualInfo* found);

    [LibraryImport(X11)]
    private static partial nuint XCreateColormap(nint display, nuint window, nint visual, int allocate);

    [LibraryImport(X11)]
    private static partial int XFreeColormap(nint display, nuint colormap);

    [LibraryImport(X11)]
    private static partial nuint XCreateWindow(nint display, nuint parent, int x, int y, uint width, uint height, uint border, int depth, uint type, nint visual, nuint given, WindowAttributes* attributes);

    [LibraryImport(X11)]
    private static partial int XDestroyWindow(nint display, nuint window);

    [LibraryImport(X11)]
    private static partial int XMapWindow(nint display, nuint window);

    [LibraryImport(X11)]
    private static partial int XUnmapWindow(nint display, nuint window);

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int XStoreName(nint display, nuint window, string name);

    [LibraryImport(X11)]
    private static partial int XSetClassHint(nint display, nuint window, ClassHint* hint);

    [LibraryImport(X11)]
    private static partial void XSetWMNormalHints(nint display, nuint window, SizeHints* hints);

    [LibraryImport(X11)]
    private static partial int XSetWMProtocols(nint display, nuint window, nuint* protocols, int count);

    [LibraryImport(X11, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint XInternAtom(nint display, string name, int onlyIfExists);

    [LibraryImport(X11)]
    private static partial int XChangeProperty(nint display, nuint window, nuint property, nuint type, int format, int mode, byte* data, int elements);

    [LibraryImport(X11)]
    private static partial int XGetWindowProperty(nint display, nuint window, nuint property, nint offset, nint length, int delete, nuint type, nuint* actualType, int* actualFormat, nuint* count, nuint* after, nint** data);

    [LibraryImport(X11)]
    private static partial int XFree(void* data);

    [LibraryImport(X11)]
    private static partial int XPending(nint display);

    [LibraryImport(X11)]
    private static partial int XNextEvent(nint display, nint* happened);

    [LibraryImport(X11)]
    private static partial nuint XLookupKeysym(nint* key, int index);

    [LibraryImport(X11)]
    private static partial int XSendEvent(nint display, nuint window, int propagate, nint mask, Message* message);

    [LibraryImport(X11)]
    private static partial int XFlush(nint display);

    [LibraryImport(Xrandr)]
    private static partial MonitorInfo* XRRGetMonitors(nint display, nuint window, int active, int* count);

    [LibraryImport(Xrandr)]
    private static partial void XRRFreeMonitors(MonitorInfo* monitors);

    [LibraryImport(Cairo)]
    private static partial nint cairo_image_surface_create_for_data(byte* data, int format, int width, int height, int stride);

    [LibraryImport(Cairo)]
    private static partial nint cairo_xlib_surface_create(nint display, nuint drawable, nint visual, int width, int height);

    [LibraryImport(Cairo)]
    private static partial int cairo_surface_status(nint surface);

    [LibraryImport(Cairo)]
    private static partial void cairo_surface_flush(nint surface);

    [LibraryImport(Cairo)]
    private static partial void cairo_surface_mark_dirty(nint surface);

    [LibraryImport(Cairo)]
    private static partial void cairo_surface_destroy(nint surface);

    [LibraryImport(Cairo)]
    private static partial nint cairo_create(nint surface);

    [LibraryImport(Cairo)]
    private static partial void cairo_destroy(nint context);

    [LibraryImport(Cairo)]
    private static partial void cairo_save(nint context);

    [LibraryImport(Cairo)]
    private static partial void cairo_restore(nint context);

    [LibraryImport(Cairo)]
    private static partial void cairo_set_operator(nint context, int op);

    [LibraryImport(Cairo)]
    private static partial void cairo_set_source_surface(nint context, nint surface, double x, double y);

    [LibraryImport(Cairo)]
    private static partial void cairo_set_source_rgb(nint context, double red, double green, double blue);

    [LibraryImport(Cairo)]
    private static partial void cairo_paint(nint context);

    [LibraryImport(Cairo)]
    private static partial void cairo_rectangle(nint context, double x, double y, double width, double height);

    [LibraryImport(Cairo)]
    private static partial void cairo_clip(nint context);

    [LibraryImport(Cairo)]
    private static partial void cairo_move_to(nint context, double x, double y);

    [LibraryImport(PangoCairo)]
    private static partial nint pango_cairo_create_layout(nint context);

    [LibraryImport(PangoCairo)]
    private static partial void pango_cairo_show_layout(nint context, nint layout);

    [LibraryImport(Pango)]
    private static partial nint pango_font_description_new();

    [LibraryImport(Pango)]
    private static partial void pango_font_description_free(nint description);

    [LibraryImport(Pango, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void pango_font_description_set_family(nint description, string family);

    [LibraryImport(Pango)]
    private static partial void pango_font_description_set_absolute_size(nint description, double size);

    [LibraryImport(Pango)]
    private static partial void pango_font_description_set_weight(nint description, int weight);

    [LibraryImport(Pango)]
    private static partial void pango_layout_set_font_description(nint layout, nint description);

    [LibraryImport(Pango, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void pango_layout_set_text(nint layout, string text, int length);

    [LibraryImport(Pango)]
    private static partial void pango_layout_set_single_paragraph_mode(nint layout, int single);

    [LibraryImport(Pango)]
    private static partial void pango_layout_set_width(nint layout, int width);

    [LibraryImport(Pango)]
    private static partial void pango_layout_set_ellipsize(nint layout, int ellipsize);

    [LibraryImport(Pango)]
    private static partial void pango_layout_set_alignment(nint layout, int alignment);

    [LibraryImport(Pango)]
    private static partial void pango_layout_get_pixel_size(nint layout, int* width, int* height);

    [LibraryImport(GObject)]
    private static partial void g_object_unref(nint instance);
}
