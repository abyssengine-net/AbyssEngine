using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.App;

/// <summary>
/// The splash's window on Windows: a window of the editor's own, made with Win32 alone before the
/// engine is loaded, on a thread of its own that runs its messages. See <see cref="Splash"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layered</b>, its pixels given whole with <c>UpdateLayeredWindow</c> and their own alpha, so its
/// rounded corners and its shadow are smooth on Windows 10 too, which rounds no window's corners;
/// <see cref="SplashLook"/> paints them. Its text is drawn by GDI into the same pixels, in Segoe UI,
/// the system's own face, the platform's for a native window before the engine's font can be.
/// </para>
/// <para>
/// <b>Aware of each monitor's scale</b> on its own thread only (<c>SetThreadDpiAwarenessContext</c>),
/// so the engine's window system still sets the process's own as it starts; sized for the scale of
/// the primary monitor, in the middle of its work area.
/// </para>
/// <para>
/// <b>Its own taskbar button</b> with the editor's icon, so it can be found among other windows;
/// not on top of them. Escape, its close button and the taskbar's Close all stop the editor opening:
/// the window is hidden at once and <see cref="Splash"/>'s stop is called off its thread.
/// </para>
/// <para>
/// <b>It hands the front to the editor's window</b> as it closes (<see cref="Close"/>), while it
/// still has it: a program in front may bring any window of its own to the front, and one that is
/// not may not. Closed first, the platform would give the front to whatever window was under it -
/// the Hub's, that started the editor - and the editor's window would come up behind. Where the
/// person went to another program meanwhile, it has not the front to give, and the editor's window
/// comes up where the platform puts it.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsSplash : IDisposable
{
    private const string ClassName = "AbyssEditorSplash";
    private const uint WmDestroy = 0x0002;
    private const uint WmClose = 0x0010;
    private const uint WmKeyDown = 0x0100;
    private const uint WmTimer = 0x0113;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmMouseLeave = 0x02A3;
    private const uint WmGone = 0x8001;
    private const int VkEscape = 0x1B;
    private const uint WsPopup = 0x80000000;
    private const uint WsExLayered = 0x00080000;
    private const uint WsExAppWindow = 0x00040000;
    private const int SwHide = 0;
    private const int SwShow = 5;
    private const uint UlwAlpha = 0x2;
    private const uint TmeLeave = 0x2;
    private const nint PerMonitorAwareV2 = -4;
    private const uint MonitorDefaultToPrimary = 1;

    /// <summary>How often it is painted again while its bar moves, in milliseconds.</summary>
    private const uint FrameMilliseconds = 33;

    /// <summary>The one shown, whose messages the window's procedure handles.</summary>
    private static WindowsSplash? s_shown;

    private readonly Thread _thread;
    private readonly Action _stop;
    private readonly bool _visible;
    private readonly ManualResetEventSlim _made = new();
    private readonly Func<float, PngPicture?> _logo;
    private readonly Lock _lock = new();
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Dictionary<(int Size, bool Bold), nint> _fonts = [];
    private nint _largeIcon;
    private nint _smallIcon;

    private string _status;
    private string? _game;
    private bool _changed = true;
    private SplashLook? _look;
    private nint _window;
    private nint _dc;
    private nint _bitmap;
    private uint* _bits;
    private uint[] _shapes = [];
    private uint[] _still = [];
    private bool _lit;
    private bool _pressed;
    private bool _tracking;
    private int _stopped;

    private WindowsSplash(string status, string? game, Func<float, PngPicture?> logo, Action stop, bool visible)
    {
        _status = status;
        _game = game;
        _logo = logo;
        _stop = stop;
        _visible = visible;
        _thread = new Thread(Run) { IsBackground = true, Name = "splash" };
    }

    /// <summary>Whether its window was made and its messages are being run.</summary>
    public bool Running { get; private set; }

    /// <summary>How big the window is, in pixels; nought until it is made.</summary>
    public int Size => _look?.Size ?? 0;

    /// <summary>
    /// Makes the window on a thread of its own and shows it - or not, for a test - and waits until
    /// it is up; null where it could not be made, which leaves the editor opening as it did before.
    /// </summary>
    /// <param name="status">What the editor is doing.</param>
    /// <param name="game">The game being opened, or null.</param>
    /// <param name="logo">The logo for a scale, the screen's pixels for each of the design's.</param>
    /// <param name="stop">What stopping it does: stops the editor opening. Called once, off its thread.</param>
    /// <param name="visible">Whether it is shown.</param>
    public static WindowsSplash? Open(string status, string? game, Func<float, PngPicture?> logo, Action stop, bool visible = true)
    {
        if (s_shown is not null)
        {
            return null;
        }

        var splash = new WindowsSplash(status, game, logo, stop, visible);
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

    /// <summary>The window's pixels as last presented, premultiplied, for a test to read; empty before the first.</summary>
    internal uint[] Presented { get; private set; } = [];

    /// <summary>Closes it and waits for its thread to end.</summary>
    public void Dispose() => Close(0);

    /// <summary>
    /// Closes it, giving the front to <paramref name="successor"/> first where it has it - the
    /// editor's window, come up - and waits for its thread to end.
    /// </summary>
    /// <param name="successor">The window that takes its place, or nought for none.</param>
    public void Close(ulong successor)
    {
        if (Running && _window != 0)
        {
            PostMessageW(_window, WmGone, (nuint)successor, 0);
        }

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

        ShowWindow(_window, SwHide);
        ThreadPool.QueueUserWorkItem(_ => _stop());
    }

    /// <summary>The window's thread: makes it, runs its messages until it is closed, and lets go of what it made.</summary>
    private void Run()
    {
        try
        {
            SetThreadDpiAwarenessContext(PerMonitorAwareV2);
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

        if (!Running)
        {
            Release();
            return;
        }

        Msg message;
        while (GetMessageW(&message, 0, 0, 0) > 0)
        {
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }

        Release();
        Running = false;
        s_shown = null;
    }

    /// <summary>Registers its class, makes its window on the primary monitor at its scale, paints it and shows it.</summary>
    private void Make()
    {
        nint instance = GetModuleHandleW(null);
        nint large = 0;
        nint small = 0;
        if (Environment.ProcessPath is { } program)
        {
            fixed (char* path = program)
            {
                ExtractIconExW(path, 0, &large, &small, 1);
            }
        }

        _largeIcon = large;
        _smallIcon = small;

        fixed (char* name = ClassName)
        {
            var type = new WndClassEx
            {
                Size = (uint)sizeof(WndClassEx),
                Procedure = (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&Procedure,
                Instance = instance,
                Icon = large,
                SmallIcon = small,
                Cursor = LoadCursorW(0, 32512),
                ClassName = name,
            };

            if (RegisterClassExW(&type) == 0)
            {
                throw new InvalidOperationException("the splash's window class could not be registered");
            }
        }

        nint monitor = MonitorFromPoint(default, MonitorDefaultToPrimary);
        var info = new MonitorInfo { Size = (uint)sizeof(MonitorInfo) };
        GetMonitorInfoW(monitor, &info);
        uint dpi = 96;
        if (GetDpiForMonitor(monitor, 0, &dpi, &dpi) != 0)
        {
            dpi = 96;
        }

        float scale = dpi / 96f;
        _look = new SplashLook(scale, _logo(scale));
        int size = _look.Size;
        int x = ((info.Work.Left + info.Work.Right) / 2) - (size / 2);
        int y = ((info.Work.Top + info.Work.Bottom) / 2) - (size / 2);

        fixed (char* name = ClassName)
        fixed (char* title = "AbyssEngine")
        {
            _window = CreateWindowExW(WsExLayered | WsExAppWindow, name, title, WsPopup, x, y, size, size, 0, 0, instance, 0);
        }

        if (_window == 0)
        {
            throw new InvalidOperationException("the splash's window could not be made");
        }

        // A picture its size the window is drawn from, rows from the top, and a device context to
        // draw its text into it with.
        var header = new BitmapInfoHeader
        {
            Size = (uint)sizeof(BitmapInfoHeader),
            Width = size,
            Height = -size,
            Planes = 1,
            BitCount = 32,
        };
        void* bits;
        _bitmap = CreateDIBSection(0, &header, 0, &bits, 0, 0);
        _dc = CreateCompatibleDC(0);
        if (_bitmap == 0 || _dc == 0)
        {
            throw new InvalidOperationException("the splash's picture could not be made");
        }

        _bits = (uint*)bits;
        SelectObject(_dc, _bitmap);
        SetBkMode(_dc, 1);

        _shapes = new uint[size * size];
        _look.PaintStill(_shapes);
        _still = new uint[size * size];

        Running = true;
        Present();
        if (_visible)
        {
            ShowWindow(_window, SwShow);
        }

        SetTimer(_window, 1, FrameMilliseconds, 0);
    }

    /// <summary>Paints it as it is now and gives the window its pixels: its text again where it changed, its bar where its light is now.</summary>
    private void Present()
    {
        if (_look is not { } look || _bits is null)
        {
            return;
        }

        int count = look.Size * look.Size;
        var pixels = new Span<uint>(_bits, count);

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
            GdiFlush();
            foreach (SplashLine line in look.Lines(Abyss.Core.EngineVersion.Current, status, game))
            {
                Write(line);
            }

            GdiFlush();
            look.Seal(pixels);
            pixels.CopyTo(_still);
        }

        _still.CopyTo(pixels);
        look.PaintMoving(pixels, _clock.Elapsed.TotalSeconds, _lit);
        GdiFlush();
        Presented = pixels.ToArray();

        var from = new Point();
        var size = new Extent { Width = look.Size, Height = look.Size };
        var blend = new BlendFunction { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
        UpdateLayeredWindow(_window, 0, null, &size, _dc, &from, 0, &blend, UlwAlpha);
    }

    /// <summary>Draws one line of text into the picture, centered in its box, cut short with an ellipsis where it does not fit.</summary>
    private void Write(SplashLine line)
    {
        if (!_fonts.TryGetValue((line.Size, line.Bold), out nint font))
        {
            fixed (char* face = "Segoe UI")
            {
                font = CreateFontW(-line.Size, 0, 0, 0, line.Bold ? 600 : 400, 0, 0, 0, 1, 0, 0, 5, 0, face);
            }

            _fonts[(line.Size, line.Bold)] = font;
        }

        SelectObject(_dc, font);

        // GDI's colors are 0x00BBGGRR.
        SetTextColor(_dc, ((line.Color & 0xFF) << 16) | (line.Color & 0xFF00) | ((line.Color >> 16) & 0xFF));
        var box = new Rect { Left = line.Left, Top = line.Top, Right = line.Left + line.Width, Bottom = line.Top + line.Height };
        fixed (char* text = line.Text)
        {
            DrawTextW(_dc, text, line.Text.Length, &box, 0x1 | 0x4 | 0x20 | 0x8000 | 0x800);
        }
    }

    /// <summary>Lets go of what it made: its window, its picture, its fonts and its class.</summary>
    private void Release()
    {
        foreach (nint font in _fonts.Values)
        {
            DeleteObject(font);
        }

        _fonts.Clear();
        if (_dc != 0)
        {
            DeleteDC(_dc);
            _dc = 0;
        }

        if (_bitmap != 0)
        {
            DeleteObject(_bitmap);
            _bitmap = 0;
            _bits = null;
        }

        fixed (char* name = ClassName)
        {
            UnregisterClassW(name, GetModuleHandleW(null));
        }

        foreach (nint icon in (nint[])[_largeIcon, _smallIcon])
        {
            if (icon != 0)
            {
                DestroyIcon(icon);
            }
        }

        _largeIcon = 0;
        _smallIcon = 0;
    }

    /// <summary>The window's messages: painted each frame, the close button lit under the pointer and clicked, Escape, Close, and its end.</summary>
    [UnmanagedCallersOnly]
    private static nint Procedure(nint window, uint message, nuint w, nint l)
    {
        if (s_shown is not { } splash)
        {
            return DefWindowProcW(window, message, w, l);
        }

        float x = (short)(l & 0xFFFF);
        float y = (short)((l >> 16) & 0xFFFF);

        switch (message)
        {
            case WmTimer:
                splash.Present();
                return 0;

            case WmMouseMove:
                if (!splash._tracking)
                {
                    var track = new TrackMouseEvent { Size = (uint)sizeof(TrackMouseEvent), Flags = TmeLeave, Window = window };
                    splash._tracking = TrackMouseEventNative(&track) != 0;
                }

                splash._lit = splash._look?.OnClose(x, y) ?? false;
                return 0;

            case WmMouseLeave:
                splash._tracking = false;
                splash._lit = false;
                splash._pressed = false;
                return 0;

            case WmLButtonDown:
                splash._pressed = splash._look?.OnClose(x, y) ?? false;
                return 0;

            case WmLButtonUp:
                if (splash._pressed && (splash._look?.OnClose(x, y) ?? false))
                {
                    splash.Stop();
                }

                splash._pressed = false;
                return 0;

            case WmKeyDown when w == VkEscape:
            case WmClose:
                splash.Stop();
                return 0;

            case WmGone:
                if (w != 0 && GetForegroundWindow() == window)
                {
                    SetForegroundWindow((nint)w);
                }

                KillTimer(window, 1);
                DestroyWindow(window);
                return 0;

            case WmDestroy:
                PostQuitMessage(0);
                return 0;

            default:
                return DefWindowProcW(window, message, w, l);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassEx
    {
        public uint Size;
        public uint Style;
        public nint Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public char* MenuName;
        public char* ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Window;
        public uint Message;
        public nuint W;
        public nint L;
        public uint Time;
        public Point At;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent
    {
        public int Width;
        public int Height;
    }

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
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte Op;
        public byte Flags;
        public byte Alpha;
        public byte Format;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrackMouseEvent
    {
        public uint Size;
        public uint Flags;
        public nint Window;
        public uint HoverTime;
    }

    [LibraryImport("user32.dll")]
    private static partial ushort RegisterClassExW(WndClassEx* type);

    [LibraryImport("user32.dll")]
    private static partial int UnregisterClassW(char* name, nint instance);

    [LibraryImport("user32.dll")]
    private static partial nint CreateWindowExW(uint exStyle, char* className, char* title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport("user32.dll")]
    private static partial nint DefWindowProcW(nint window, uint message, nuint w, nint l);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial int ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    private static partial int PostMessageW(nint window, uint message, nuint w, nint l);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(Msg* message, nint window, uint min, uint max);

    [LibraryImport("user32.dll")]
    private static partial int TranslateMessage(Msg* message);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(Msg* message);

    [LibraryImport("user32.dll")]
    private static partial void PostQuitMessage(int code);

    [LibraryImport("user32.dll")]
    private static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);

    [LibraryImport("user32.dll")]
    private static partial int KillTimer(nint window, nuint id);

    [LibraryImport("user32.dll")]
    private static partial int UpdateLayeredWindow(nint window, nint screen, Point* at, Extent* size, nint source, Point* from, uint key, BlendFunction* blend, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "TrackMouseEvent")]
    private static partial int TrackMouseEventNative(TrackMouseEvent* track);

    [LibraryImport("user32.dll")]
    private static partial nint LoadCursorW(nint instance, nint name);

    [LibraryImport("user32.dll")]
    private static partial int DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    [LibraryImport("user32.dll")]
    private static partial int SetForegroundWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(Point at, uint flags);

    [LibraryImport("user32.dll")]
    private static partial int GetMonitorInfoW(nint monitor, MonitorInfo* info);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);

    [LibraryImport("user32.dll")]
    private static partial int DrawTextW(nint dc, char* text, int length, Rect* box, uint format);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int kind, uint* x, uint* y);

    [LibraryImport("shell32.dll")]
    private static partial uint ExtractIconExW(char* file, int index, nint* large, nint* small, uint count);

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? name);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint dc, BitmapInfoHeader* info, uint usage, void** bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint thing);

    [LibraryImport("gdi32.dll")]
    private static partial int DeleteObject(nint thing);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, char* face);

    [LibraryImport("gdi32.dll")]
    private static partial int SetBkMode(nint dc, int mode);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetTextColor(nint dc, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial int GdiFlush();
}
