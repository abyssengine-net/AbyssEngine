using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A build on the editor's Dock tile: while it is under way, the editor's icon with a bar along its foot, filled as far
/// as the build is, or striped while it cannot say; a failure unseen as a badge, which the Dock has where the taskbar of
/// Windows has a red bar. The Dock shows a tile's own view only as drawn when told, so each change is told with
/// <c>display</c>. On the main thread, where the editor's frames run, which AppKit asks of every view.
/// </summary>
/// <remarks>
/// The bar is drawn here, a picture for each fraction, not AppKit's <c>NSProgressIndicator</c>, which the Dock, showing
/// only what was drawn when told, caught in the middle of its own animations: its indeterminate bar, a short piece moving
/// along the track, froze into a sliver at its start that read as a build barely begun, and a determinate one kept the
/// value it was moving from. Stripes along the whole bar read as under way standing still.
/// </remarks>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacDockTile : ITaskbarPlatform, IDisposable
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary>How tall the bar's picture is, in points, as AppKit draws a bar of the regular size.</summary>
    private const double BarHeight = 20;

    /// <summary>How thick the bar's track is, in points, as the track of AppKit's regular bar.</summary>
    private const double Track = 6;

    /// <summary>How wide each stripe is along the track, in points.</summary>
    private const double Stripe = 5;

    /// <summary>The pixels in a point the bar is drawn at, a Retina screen's.</summary>
    private const int Scale = 2;

    /// <summary>The badge of a failure unseen.</summary>
    private const string FailedBadge = "!";

    private nint _view;
    private nint _bar;
    private nint _striped;
    private double _barWidth;

    /// <inheritdoc/>
    public bool Show(TaskbarProgress progress)
    {
        nint tile = Send(Application, Selector("dockTile"));
        if (tile == 0)
        {
            return false;
        }

        if (progress.State is TaskbarState.Working or TaskbarState.Progress && Made(tile) is var view and not 0)
        {
            if (progress.State is TaskbarState.Working)
            {
                _ = Send(_bar, Selector("setImage:"), _striped);
            }
            else
            {
                // A new picture each time, which the bar's view draws as it is when told.
                nint filled = Bar(_barWidth, progress.Fraction);
                _ = Send(_bar, Selector("setImage:"), filled);
                if (filled != 0)
                {
                    _ = Send(filled, Selector("release"));
                }
            }

            _ = Send(tile, Selector("setContentView:"), view);
        }
        else
        {
            // Nil gives the tile back to the Dock, which then draws the executable's own icon - for an editor with no
            // bundle, the generic one of a lone program - rather than the one the editor gave the application, until
            // it is given that again.
            _ = Send(tile, Selector("setContentView:"), 0);
            _ = Send(Application, Selector("setApplicationIconImage:"), Send(Application, Selector("applicationIconImage")));
        }

        _ = Send(tile, Selector("setBadgeLabel:"), progress.State is TaskbarState.Failed ? Text(FailedBadge) : 0);
        _ = Send(tile, Selector("display"));
        return true;
    }

    /// <inheritdoc/>
    public bool TakeLost() => false;

    /// <summary>Lets go of the tile's view, its bar and the stripes.</summary>
    public void Dispose()
    {
        if (_view != 0)
        {
            if (_striped != 0)
            {
                _ = Send(_striped, Selector("release"));
            }

            _ = Send(_bar, Selector("release"));
            _ = Send(_view, Selector("release"));
            _view = 0;
            _bar = 0;
            _striped = 0;
        }
    }

    private static nint Application => Send(Class("NSApplication"), Selector("sharedApplication"));

    /// <summary>
    /// The tile's view, made once: the application's icon, as the editor set it, at the tile's size, and the bar's view
    /// over its foot, with the stripes drawn for it.
    /// </summary>
    private nint Made(nint tile)
    {
        if (_view != 0)
        {
            return _view;
        }

        Size size = SendSize(tile, Selector("size"));
        if (size.Width <= 0 || size.Height <= 0)
        {
            return 0;
        }

        nint view = SendRect(Send(Class("NSImageView"), Selector("alloc")), Selector("initWithFrame:"), new Rect(0, 0, size.Width, size.Height));
        _ = Send(view, Selector("setImage:"), Send(Application, Selector("applicationIconImage")));

        // Along the icon's foot, a tenth in from each side.
        Rect foot = new(size.Width * 0.1, size.Height * 0.06, size.Width * 0.8, BarHeight);
        nint bar = SendRect(Send(Class("NSImageView"), Selector("alloc")), Selector("initWithFrame:"), foot);
        _ = Send(view, Selector("addSubview:"), bar);

        _view = view;
        _bar = bar;
        _barWidth = foot.Width;
        _striped = Bar(foot.Width, null);
        return view;
    }

    /// <summary>
    /// The bar as an <c>NSImage</c> <paramref name="width"/> points across and <see cref="BarHeight"/> tall, which the
    /// caller releases: a track as thick as AppKit's, its ends round, filled in the system's blue as far as
    /// <paramref name="fraction"/> on a faint white, or in slanting stripes of the system's blue and a paler one where
    /// it is null; 0 if it could not be drawn.
    /// </summary>
    private static nint Bar(double width, float? fraction)
    {
        int across = (int)Math.Ceiling(width * Scale);
        int down = (int)(BarHeight * Scale);
        nint space = CGColorSpaceCreateDeviceRGB();
        nint context = CGBitmapContextCreate(null, (nuint)across, (nuint)down, 8, (nuint)(across * 4), space, 1 /* premultiplied RGBA */);
        CFRelease(space);
        if (context == 0)
        {
            return 0;
        }

        double thick = Track * Scale;
        double bottom = (down - thick) / 2;
        nint track = CGPathCreateWithRoundedRect(new Rect(0, bottom, across, thick), thick / 2, thick / 2, 0);
        CGContextAddPath(context, track);
        CGContextClip(context);
        CFRelease(track);

        if (fraction is float done)
        {
            CGContextSetRGBFillColor(context, 1, 1, 1, 0.35);
            CGContextFillRect(context, new Rect(0, bottom, across, thick));
            if (done > 0)
            {
                // At least as long as the track is thick, so a build just begun shows its round end.
                double filled = Math.Max(thick, across * Math.Min(done, 1));
                nint part = CGPathCreateWithRoundedRect(new Rect(0, bottom, filled, thick), thick / 2, thick / 2, 0);
                CGContextSetRGBFillColor(context, 0, 0.48, 1, 1);
                CGContextAddPath(context, part);
                CGContextFillPath(context);
                CFRelease(part);
            }
        }
        else
        {
            // The paler blue under all of it, the system's blue in stripes leaning as far as the track is thick.
            CGContextSetRGBFillColor(context, 0.6, 0.8, 1, 1);
            CGContextFillRect(context, new Rect(0, bottom, across, thick));
            CGContextSetRGBFillColor(context, 0, 0.48, 1, 1);
            double wide = Stripe * Scale;
            for (double x = -thick; x < across; x += wide * 2)
            {
                CGContextMoveToPoint(context, x, bottom);
                CGContextAddLineToPoint(context, x + wide, bottom);
                CGContextAddLineToPoint(context, x + wide + thick, bottom + thick);
                CGContextAddLineToPoint(context, x + thick, bottom + thick);
                CGContextClosePath(context);
            }

            CGContextFillPath(context);
        }

        nint picture = CGBitmapContextCreateImage(context);
        CFRelease(context);
        if (picture == 0)
        {
            return 0;
        }

        nint image = SendImage(Send(Class("NSImage"), Selector("alloc")), Selector("initWithCGImage:size:"), picture, new Size { Width = width, Height = BarHeight });
        CFRelease(picture);
        return image;
    }

    private static nint Text(string text) => SendText(Class("NSString"), Selector("stringWithUTF8String:"), text);

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public double Width;
        public double Height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct Rect(double x, double y, double width, double height)
    {
        public readonly double X = x;
        public readonly double Y = y;
        public readonly double Width = width;
        public readonly double Height = height;
    }

    [LibraryImport(ObjC, EntryPoint = "objc_getClass", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Class(string name);

    [LibraryImport(ObjC, EntryPoint = "sel_registerName", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint Selector(string name);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);

    /// <summary>A <c>DllImport</c>, as a rectangle is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendRect(nint receiver, nint selector, Rect rect);

    /// <summary>A <c>DllImport</c>, as a size is returned by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern Size SendSize(nint receiver, nint selector);

    /// <summary>A <c>DllImport</c>, as a size is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendImage(nint receiver, nint selector, nint image, Size size);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint made);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreateImage(nint context);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern nint CGPathCreateWithRoundedRect(Rect rect, double cornerWidth, double cornerHeight, nint transform);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextAddPath(nint context, nint path);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextClip(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSetRGBFillColor(nint context, double red, double green, double blue, double alpha);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern void CGContextFillRect(nint context, Rect rect);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextMoveToPoint(nint context, double x, double y);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextAddLineToPoint(nint context, double x, double y);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextClosePath(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextFillPath(nint context);
}
