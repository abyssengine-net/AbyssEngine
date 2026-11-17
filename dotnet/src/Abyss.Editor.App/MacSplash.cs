using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.App;

/// <summary>
/// The splash's window on a Mac: an AppKit window of the editor's own, made through the Objective-C runtime before the
/// engine is loaded, on the main thread, the only one AppKit lets make one. See <see cref="Splash"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>On the main thread, which the editor goes on opening on.</b> AppKit's windows are the main thread's, and so is
/// the engine's window system, which takes over the application this one was made in as it starts (winit makes its
/// own delegate the application's, and starts it). So while the game builds — most of the wait — the build is run on
/// a thread of its own and the main thread runs the splash's events (<see cref="Meanwhile"/>): its close button, lit
/// under the pointer, and Escape. The application is not said to have finished launching here, which is the engine's
/// to say as it starts; until it does, the splash's events are taken off the queue and handed on by hand.
/// </para>
/// <para>
/// <b>Its bar's light runs on without the main thread</b>, a Core Animation of the bar's frames run by the window
/// server, so it goes on moving while the engine starts, the game's scripts load and the scene opens, all of it the
/// main thread's, before the engine's first frame closes the splash.
/// </para>
/// <para>
/// <b>Painted as on Windows</b> by <see cref="SplashLook"/>, its pixels shown as they are, transparent round the
/// square so its corners and shadow are its own; its text drawn by Core Text in the system's face, as Segoe UI is
/// Windows'. Its window is borderless and becomes the key window, so Escape reaches it; the application is a regular
/// one, so the Dock shows the editor's icon from the moment the splash is up.
/// </para>
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacSplash : IDisposable
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreText = "/System/Library/Frameworks/CoreText.framework/CoreText";
    private const string Foundation = "/System/Library/Frameworks/Foundation.framework/Foundation";
    private const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    private const string QuartzCore = "/System/Library/Frameworks/QuartzCore.framework/QuartzCore";

    /// <summary>The Objective-C class of its window: a borderless <c>NSWindow</c> that can be the key window.</summary>
    private const string WindowClass = "AbyssSplashWindow";

    private const nint LeftMouseDown = 1;
    private const nint LeftMouseUp = 2;
    private const nint KeyDown = 10;
    private const nint EscapeKey = 53;

    /// <summary><c>kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little</c>: blue, green, red and alpha in memory, as <see cref="SplashLook"/> paints.</summary>
    private const uint Premultiplied = 2 | (2 << 12);

    /// <summary>How many of the bar's frames its light runs through each time across.</summary>
    private const int BarFrames = 48;

    /// <summary>How long the main thread waits for an event before painting again, in seconds.</summary>
    private const double FrameSeconds = 1.0 / 30.0;

    /// <summary>The one shown.</summary>
    private static MacSplash? s_shown;

    private readonly Action _stop;
    private readonly SplashLook _look;
    private readonly Lock _lock = new();
    private readonly uint[] _shapes;

    private string _status;
    private string? _game;
    private bool _changed = true;
    private bool _lit;
    private bool _pressed;
    private int _stopped;
    private nint _window;
    private nint _layer;
    private nint _bar;

    private MacSplash(string status, string? game, SplashLook look, Action stop)
    {
        _status = status;
        _game = game;
        _look = look;
        _stop = stop;
        _shapes = new uint[look.Size * look.Size];
        look.PaintStill(_shapes);
    }

    /// <summary>Whether its window is up.</summary>
    public bool Running => _window != 0;

    /// <summary>
    /// Makes the window and shows it, in the middle of the main screen at its scale; null off the main thread, where
    /// AppKit makes no window, or where it could not be made, which leaves the editor opening as it did before.
    /// </summary>
    /// <param name="status">What the editor is doing.</param>
    /// <param name="game">The game being opened, or null.</param>
    /// <param name="logo">The logo for a scale, the screen's pixels for each of the design's.</param>
    /// <param name="stop">What stopping it does: stops the editor opening. Called once, on the main thread.</param>
    public static MacSplash? Open(string status, string? game, Func<float, PngPicture?> logo, Action stop)
    {
        if (s_shown is not null || !Frameworks() || (byte)Send(Class("NSThread"), Selector("isMainThread")) == 0)
        {
            return null;
        }

        nint pool = AutoreleasePoolPush();
        try
        {
            nint screen = Send(Class("NSScreen"), Selector("mainScreen"));
            double scale = screen == 0 ? 1 : SendDouble(screen, Selector("backingScaleFactor"));
            var look = new SplashLook((float)scale, logo((float)scale));
            var splash = new MacSplash(status, game, look, stop);
            splash.Make();
            s_shown = splash;
            return splash;
        }
        catch (Exception failed) when (failed is DllNotFoundException or EntryPointNotFoundException or InvalidOperationException)
        {
            return null;
        }
        finally
        {
            AutoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// Says what the editor is doing now, and which game, where it is known now: painted at once on the main thread,
    /// and from another, as the main thread next runs the splash's events.
    /// </summary>
    public void Say(string status, string? game)
    {
        lock (_lock)
        {
            _status = status;
            _game = game ?? _game;
            _changed = true;
        }

        if (Running && OnMainThread)
        {
            nint pool = AutoreleasePoolPush();
            Present();
            AutoreleasePoolPop(pool);
        }
    }

    /// <summary>
    /// Does <paramref name="work"/> on a thread of its own while the main thread runs the splash's events and paints
    /// it, and gives back what it gave, or throws what it threw; done here and now off the main thread or with the
    /// splash gone.
    /// </summary>
    public T Meanwhile<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (!Running || !OnMainThread)
        {
            return work();
        }

        var done = Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        nint application = Send(Class("NSApplication"), Selector("sharedApplication"));
        nint mode = Export(Foundation, "NSDefaultRunLoopMode");
        while (!done.IsCompleted)
        {
            nint pool = AutoreleasePoolPush();
            nint until = SendDouble(Class("NSDate"), Selector("dateWithTimeIntervalSinceNow:"), FrameSeconds);
            while (Send(application, Selector("nextEventMatchingMask:untilDate:inMode:dequeue:"), unchecked((nint)ulong.MaxValue), until, mode, 1) is var happened and not 0)
            {
                if (!Handled(happened))
                {
                    Send(application, Selector("sendEvent:"), happened);
                }

                until = Send(Class("NSDate"), Selector("distantPast"));
            }

            if (Running)
            {
                Present();
            }

            AutoreleasePoolPop(pool);
        }

        return done.GetAwaiter().GetResult();
    }

    /// <summary>Closes it.</summary>
    public void Dispose() => Close(0);

    /// <summary>
    /// Closes it as the editor's window comes up, making that window the key one, so the keyboard is the editor's
    /// as it was the splash's. A window the engine keeps hidden until it is where it was is left so: made key, it
    /// would be shown before it is there, and zoomed on screen where it was closed maximized; the engine makes it
    /// key as it shows it.
    /// </summary>
    /// <param name="successor">The editor's window's <c>NSView</c>, or nought for none.</param>
    public void Close(ulong successor)
    {
        if (!Running || !OnMainThread)
        {
            return;
        }

        nint pool = AutoreleasePoolPush();
        Send(_window, Selector("orderOut:"), 0);
        Send(_window, Selector("close"));
        Send(_window, Selector("release"));
        Send(_bar, Selector("release"));
        Send(_layer, Selector("release"));
        _window = 0;
        _layer = 0;
        _bar = 0;
        s_shown = null;

        if (successor != 0 && Send((nint)successor, Selector("window")) is var main and not 0
            && (byte)Send(main, Selector("isVisible")) != 0)
        {
            Send(main, Selector("makeKeyAndOrderFront:"), 0);
        }

        AutoreleasePoolPop(pool);
    }

    /// <summary>Hides it and stops the editor opening, once: Escape or its close button.</summary>
    internal void Stop()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        if (Running)
        {
            Send(_window, Selector("orderOut:"), 0);
        }

        _stop();
    }

    /// <summary>
    /// What it shows but its bar's light, in its pixels, premultiplied: <see cref="SplashLook.PaintStill"/>'s, its
    /// text drawn by Core Text over them, sealed, and its close button, lit or not. Made with no window, for a test too.
    /// </summary>
    internal static uint[] Painted(SplashLook look, uint[] shapes, string status, string? game, bool lit)
    {
        int size = look.Size;
        var pixels = new uint[size * size];
        nint space = CGColorSpaceCreateDeviceRGB();
        nint context = CGBitmapContextCreate(null, (nuint)size, (nuint)size, 8, (nuint)size * 4, space, Premultiplied);
        CFRelease(space);
        if (context == 0)
        {
            throw new InvalidOperationException("the splash's picture could not be made");
        }

        try
        {
            var drawn = new Span<uint>((void*)CGBitmapContextGetData(context), size * size);
            shapes.CopyTo(drawn);
            foreach (SplashLine line in look.Lines(Abyss.Core.EngineVersion.Current, status, game))
            {
                Write(context, size, line);
            }

            drawn.CopyTo(pixels);
        }
        finally
        {
            CFRelease(context);
        }

        look.Seal(pixels);
        look.PaintMoving(pixels, 0, lit);
        return pixels;
    }

    /// <summary>Its class, its window and its layers, the bar's light set running, and the window shown at the front.</summary>
    private void Make()
    {
        int size = _look.Size;
        double points = size / (double)_look.Scale;
        var frame = new Rect { Width = points, Height = points };

        _window = SendWindow(Send(WindowType(), Selector("alloc")), Selector("initWithContentRect:styleMask:backing:defer:"), frame, 0, 2, 0);
        if (_window == 0)
        {
            throw new InvalidOperationException("the splash's window could not be made");
        }

        Send(_window, Selector("setReleasedWhenClosed:"), 0);
        Send(_window, Selector("setOpaque:"), 0);
        Send(_window, Selector("setBackgroundColor:"), Send(Class("NSColor"), Selector("clearColor")));
        Send(_window, Selector("setHasShadow:"), 0);
        Send(_window, Selector("setTitle:"), Text("AbyssEngine"));

        // The window's view hosts a layer of its own, the picture; the bar's frames run in one over its bottom rows.
        _layer = Send(Send(Class("CALayer"), Selector("alloc")), Selector("init"));
        SendDouble(_layer, Selector("setContentsScale:"), _look.Scale);
        SendRect(_layer, Selector("setFrame:"), frame);
        (int top, int bottom) = _look.BarRows();
        _bar = Send(Send(Class("CALayer"), Selector("alloc")), Selector("init"));
        SendDouble(_bar, Selector("setContentsScale:"), _look.Scale);
        SendRect(_bar, Selector("setFrame:"), new Rect { Y = (size - bottom) / (double)_look.Scale, Width = points, Height = (bottom - top) / (double)_look.Scale });
        Send(_layer, Selector("addSublayer:"), _bar);

        nint view = SendRect(Send(Class("NSView"), Selector("alloc")), Selector("initWithFrame:"), frame);
        Send(view, Selector("setLayer:"), _layer);
        Send(view, Selector("setWantsLayer:"), 1);
        Send(_window, Selector("setContentView:"), view);
        Send(view, Selector("release"));

        Run();
        Present();

        nint application = Send(Class("NSApplication"), Selector("sharedApplication"));
        Send(application, Selector("setActivationPolicy:"), 0);
        string icon = Path.Combine(Host.EditorAssets, "icons", "logo", "abyss_256.png");
        if (MacIcon.Image(icon) is var image and not 0)
        {
            Send(application, Selector("setApplicationIconImage:"), image);
            Send(image, Selector("release"));
        }

        Send(_window, Selector("center"));
        Send(_window, Selector("makeKeyAndOrderFront:"), 0);
        Send(application, Selector((byte)Send(application, Selector("respondsToSelector:"), Selector("activate")) != 0 ? "activate" : "activateIgnoringOtherApps:"), 1);
        Send(Class("CATransaction"), Selector("flush"));
    }

    /// <summary>Sets the bar's light running across, frame by frame, for as long as the splash is up.</summary>
    private void Run()
    {
        int size = _look.Size;
        (int top, int bottom) = _look.BarRows();
        var pixels = new uint[size * size];
        nint frames = Send(Send(Class("NSMutableArray"), Selector("alloc")), Selector("init"));
        for (int index = 0; index < BarFrames; index++)
        {
            _shapes.CopyTo(pixels, 0);
            _look.PaintMoving(pixels, SplashLook.BarSeconds * index / BarFrames, false);
            nint image = Image(pixels.AsSpan(top * size, (bottom - top) * size), size, bottom - top);
            Send(frames, Selector("addObject:"), image);
            CFRelease(image);
        }

        nint light = Send(Send(Class("CAKeyframeAnimation"), Selector("alloc")), Selector("init"));
        Send(light, Selector("setKeyPath:"), Text("contents"));
        Send(light, Selector("setValues:"), frames);
        Send(light, Selector("setCalculationMode:"), Export(QuartzCore, "kCAAnimationDiscrete"));
        SendDouble(light, Selector("setDuration:"), SplashLook.BarSeconds);
        SendFloat(light, Selector("setRepeatCount:"), float.PositiveInfinity);
        Send(_bar, Selector("addAnimation:forKey:"), light, Text("light"));
        Send(light, Selector("release"));
        Send(frames, Selector("release"));
    }

    /// <summary>Paints it again where its text changed or its close button is lit or not now, and shows it.</summary>
    private void Present()
    {
        // The pointer, in the window's points from its bottom left.
        Point pointer = SendPoint(_window, Selector("mouseLocationOutsideOfEventStream"));
        bool lit = _look.OnClose((float)(pointer.X * _look.Scale), _look.Size - (float)(pointer.Y * _look.Scale));

        string status;
        string? game;
        lock (_lock)
        {
            if (!_changed && lit == _lit)
            {
                return;
            }

            _changed = false;
            status = _status;
            game = _game;
        }

        _lit = lit;
        uint[] pixels = Painted(_look, _shapes, status, game, lit);
        nint image = Image(pixels, _look.Size, _look.Size);
        Send(Class("CATransaction"), Selector("begin"));
        Send(Class("CATransaction"), Selector("setDisableActions:"), 1);
        Send(_layer, Selector("setContents:"), image);
        Send(Class("CATransaction"), Selector("commit"));
        Send(Class("CATransaction"), Selector("flush"));
        CFRelease(image);
    }

    /// <summary>Whether an event is the splash's own, answered here: its close button pressed and let go, or Escape.</summary>
    private bool Handled(nint happened)
    {
        nint type = Send(happened, Selector("type"));
        if (type == KeyDown && (Send(happened, Selector("keyCode")) & 0xFFFF) == EscapeKey)
        {
            Stop();
            return true;
        }

        if ((type != LeftMouseDown && type != LeftMouseUp) || !Running || Send(happened, Selector("window")) != _window)
        {
            return false;
        }

        Point at = SendPoint(happened, Selector("locationInWindow"));
        bool onClose = _look.OnClose((float)(at.X * _look.Scale), _look.Size - (float)(at.Y * _look.Scale));
        if (type == LeftMouseDown)
        {
            _pressed = onClose;
        }
        else
        {
            if (_pressed && onClose)
            {
                Stop();
            }

            _pressed = false;
        }

        return true;
    }

    /// <summary>One line of text drawn into a picture by Core Text, centered in its box, cut short with an ellipsis where it does not fit.</summary>
    private static void Write(nint context, int size, SplashLine line)
    {
        nint pool = AutoreleasePoolPush();
        nint font = SendFont(Class("NSFont"), Selector("systemFontOfSize:weight:"), line.Size, line.Bold ? 0.3 : 0.0);
        nint color = CGColorCreateSRGB(((line.Color >> 16) & 0xFF) / 255.0, ((line.Color >> 8) & 0xFF) / 255.0, (line.Color & 0xFF) / 255.0, 1);
        nint* keys = stackalloc nint[] { Export(CoreText, "kCTFontAttributeName"), Export(CoreText, "kCTForegroundColorAttributeName") };
        nint* values = stackalloc nint[] { font, color };
        nint attributes = CFDictionaryCreate(0, keys, values, 2, ExportAddress(CoreFoundation, "kCFTypeDictionaryKeyCallBacks"), ExportAddress(CoreFoundation, "kCFTypeDictionaryValueCallBacks"));

        nint whole = Line(line.Text, attributes);
        double ascent;
        double descent;
        double leading;
        double width = CTLineGetTypographicBounds(whole, &ascent, &descent, &leading);
        nint drawn = whole;
        if (width > line.Width)
        {
            nint ellipsis = Line("…", attributes);
            drawn = CTLineCreateTruncatedLine(whole, line.Width, 1, ellipsis);
            CFRelease(ellipsis);
            if (drawn == 0)
            {
                drawn = whole;
            }
            else
            {
                width = CTLineGetTypographicBounds(drawn, &ascent, &descent, &leading);
            }
        }

        // From the picture's bottom, as Core Graphics counts: the line's cell centered in its box, as GDI's is.
        double x = line.Left + ((line.Width - width) / 2);
        double baseline = size - (line.Top + ((line.Height - (ascent + descent)) / 2) + ascent);
        CGContextSetTextPosition(context, x, baseline);
        CTLineDraw(drawn, context);

        if (drawn != whole)
        {
            CFRelease(drawn);
        }

        CFRelease(whole);
        CFRelease(attributes);
        CFRelease(color);
        AutoreleasePoolPop(pool);
    }

    private static nint Line(string text, nint attributes)
    {
        nint chars;
        fixed (char* characters = text)
        {
            chars = CFStringCreateWithCharacters(0, characters, text.Length);
        }

        nint attributed = CFAttributedStringCreate(0, chars, attributes);
        nint line = CTLineCreateWithAttributedString(attributed);
        CFRelease(attributed);
        CFRelease(chars);
        return line;
    }

    /// <summary>A Core Graphics picture of premultiplied pixels, rows from the top; released by the caller.</summary>
    private static nint Image(ReadOnlySpan<uint> pixels, int width, int height)
    {
        nint space = CGColorSpaceCreateDeviceRGB();
        nint context = CGBitmapContextCreate(null, (nuint)width, (nuint)height, 8, (nuint)width * 4, space, Premultiplied);
        CFRelease(space);
        if (context == 0)
        {
            throw new InvalidOperationException("the splash's picture could not be made");
        }

        pixels[..(width * height)].CopyTo(new Span<uint>((void*)CGBitmapContextGetData(context), width * height));
        nint image = CGBitmapContextCreateImage(context);
        CFRelease(context);
        return image;
    }

    /// <summary>Its window's class, made once: a borderless window says it cannot be the key one unless asked.</summary>
    private static nint WindowType()
    {
        nint made = Class(WindowClass);
        if (made != 0)
        {
            return made;
        }

        made = AllocateClassPair(Class("NSWindow"), WindowClass, 0);
        AddMethod(made, Selector("canBecomeKeyWindow"), (nint)(delegate* unmanaged[Cdecl]<nint, nint, byte>)&Yes, "c@:");
        RegisterClassPair(made);
        return made;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte Yes(nint self, nint command) => 1;

    private static bool OnMainThread => (byte)Send(Class("NSThread"), Selector("isMainThread")) != 0;

    // AppKit, Core Animation and Core Text, none of which anything the editor runs before the engine has loaded.
    private static bool Frameworks() =>
        NativeLibrary.TryLoad(Foundation, out _) & NativeLibrary.TryLoad(AppKit, out _) & NativeLibrary.TryLoad(QuartzCore, out _) & NativeLibrary.TryLoad(CoreText, out _);

    // A framework's constant object, as the variable it exports holds it.
    private static nint Export(string framework, string name) => *(nint*)ExportAddress(framework, name);

    private static nint ExportAddress(string framework, string name) => NativeLibrary.GetExport(NativeLibrary.Load(framework), name);

    // An NSString the pool round the call releases.
    private static nint Text(string text) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), text);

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
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_allocateClassPair", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint AllocateClassPair(nint superclass, string name, nint extraBytes);

    [LibraryImport(ObjC, EntryPoint = "objc_registerClassPair")]
    private static partial void RegisterClassPair(nint made);

    [LibraryImport(ObjC, EntryPoint = "class_addMethod", StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte AddMethod(nint made, nint selector, nint implementation, string types);

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPush")]
    private static partial nint AutoreleasePoolPush();

    [LibraryImport(ObjC, EntryPoint = "objc_autoreleasePoolPop")]
    private static partial void AutoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint first, nint second);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint first, nint second, nint third, nint fourth);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial double SendDouble(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendDouble(nint receiver, nint selector, double argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendFloat(nint receiver, nint selector, float argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendFont(nint receiver, nint selector, double size, double weight);

    /// <summary>A <c>DllImport</c>, as a rectangle is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendRect(nint receiver, nint selector, Rect rect);

    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendWindow(nint receiver, nint selector, Rect rect, nuint style, nuint backing, byte defer);

    /// <summary>A <c>DllImport</c>, as a point is returned by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern Point SendPoint(nint receiver, nint selector);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint made);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFStringCreateWithCharacters(nint allocator, char* characters, nint length);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFAttributedStringCreate(nint allocator, nint text, nint attributes);

    [LibraryImport(CoreFoundation)]
    private static partial nint CFDictionaryCreate(nint allocator, nint* keys, nint* values, nint count, nint keyCallBacks, nint valueCallBacks);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextGetData(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreateImage(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorCreateSRGB(double red, double green, double blue, double alpha);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSetTextPosition(nint context, double x, double y);

    [LibraryImport(CoreText)]
    private static partial nint CTLineCreateWithAttributedString(nint text);

    [LibraryImport(CoreText)]
    private static partial double CTLineGetTypographicBounds(nint line, double* ascent, double* descent, double* leading);

    [LibraryImport(CoreText)]
    private static partial nint CTLineCreateTruncatedLine(nint line, double width, uint truncation, nint token);

    [LibraryImport(CoreText)]
    private static partial void CTLineDraw(nint line, nint context);
}
