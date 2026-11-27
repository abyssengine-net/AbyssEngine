using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's icon in a Mac's Dock: its two layers, the background and the logo over it, put together on the
/// rounded square a Mac's application icons are, as macOS does an icon of an application's bundle.
/// </summary>
/// <remarks>
/// An icon given the application while it runs is shown as it is, macOS rounding only a bundle's, and an editor run
/// as a lone program, as one built where it runs is, has no bundle (one run from its app has the app's icon, see
/// <see cref="ViewModels.EditorBundle"/>), so the square is cut here: Apple's grid, a plate of 824 in 1024 with a
/// shadow under it, its corners the continuous curve of a superellipse rather than a rounded rectangle's arcs. Without
/// the layers the logo is shown as it is, round.
/// </remarks>
[SupportedOSPlatform("macos")]
internal static unsafe partial class MacIcon
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    private const int Canvas = 1024;
    private const int Plate = 824;

    // The curve of the plate's sides, which a Mac's icons are cut by.
    private const double Squareness = 5;

    /// <summary>
    /// The icon as an <c>NSImage</c>, which the caller releases; the Mac's layers beside <paramref name="logo"/> put
    /// together if they are there, otherwise <paramref name="logo"/> itself; 0 if neither could be read.
    /// </summary>
    public static nint Image(string logo)
    {
        string folder = Path.GetDirectoryName(logo) ?? string.Empty;
        string background = Path.Combine(folder, "abyss_macos_background.png");
        string foreground = Path.Combine(folder, "abyss_macos_foreground.png");
        if (File.Exists(background) && File.Exists(foreground) && Composed(background, foreground) is var made and not 0)
        {
            nint image = SendSize(Send(Class("NSImage"), Selector("alloc")), Selector("initWithCGImage:size:"), made, new Size { Width = Canvas, Height = Canvas });
            CFRelease(made);
            return image;
        }

        return File.Exists(logo)
            ? Send(Send(Class("NSImage"), Selector("alloc")), Selector("initWithContentsOfFile:"), SendText(Class("NSString"), Selector("stringWithUTF8String:"), logo))
            : 0;
    }

    private static nint Composed(string background, string foreground)
    {
        nint under = Png(background);
        nint over = Png(foreground);
        nint space = CGColorSpaceCreateDeviceRGB();
        nint context = CGBitmapContextCreate(null, Canvas, Canvas, 8, Canvas * 4, space, 1 /* premultiplied RGBA */);
        CFRelease(space);
        if (under == 0 || over == 0 || context == 0)
        {
            Release(under, over, context);
            return 0;
        }

        CGContextSetInterpolationQuality(context, 3 /* high */);
        nint plate = Squircle((Canvas - Plate) / 2.0, Plate);
        Rect inside = new() { X = (Canvas - Plate) / 2.0, Y = (Canvas - Plate) / 2.0, Width = Plate, Height = Plate };

        // The shadow, of the plate filled once before it is painted over.
        nint shadow = CGColorCreateSRGB(0, 0, 0, 0.35);
        CGContextSaveGState(context);
        CGContextSetShadowWithColor(context, new Size { Width = 0, Height = -12 }, 28, shadow);
        CGContextSetFillColorWithColor(context, shadow);
        CGContextAddPath(context, plate);
        CGContextFillPath(context);
        CGContextRestoreGState(context);
        CFRelease(shadow);

        CGContextSaveGState(context);
        CGContextAddPath(context, plate);
        CGContextClip(context);
        CGContextDrawImage(context, inside, under);
        CGContextDrawImage(context, inside, over);
        CGContextRestoreGState(context);

        nint made = CGBitmapContextCreateImage(context);
        CFRelease(plate);
        Release(under, over, context);
        return made;
    }

    // A square of the given side from the given corner, its sides the superellipse |x|^n + |y|^n = 1.
    private static nint Squircle(double from, double side)
    {
        nint path = CGPathCreateMutable();
        double half = side / 2;
        const int Steps = 256;
        for (int i = 0; i < Steps; i++)
        {
            double angle = 2 * Math.PI * i / Steps;
            (double sin, double cos) = Math.SinCos(angle);
            double x = from + half + (half * Math.Sign(cos) * Math.Pow(Math.Abs(cos), 2 / Squareness));
            double y = from + half + (half * Math.Sign(sin) * Math.Pow(Math.Abs(sin), 2 / Squareness));
            if (i == 0)
            {
                CGPathMoveToPoint(path, 0, x, y);
            }
            else
            {
                CGPathAddLineToPoint(path, 0, x, y);
            }
        }

        CGPathCloseSubpath(path);
        return path;
    }

    private static nint Png(string file)
    {
        nint provider = CGDataProviderCreateWithFilename(file);
        if (provider == 0)
        {
            return 0;
        }

        nint image = CGImageCreateWithPNGDataProvider(provider, 0, 1, 0);
        CFRelease(provider);
        return image;
    }

    private static void Release(params nint[] made)
    {
        foreach (nint each in made)
        {
            if (each != 0)
            {
                CFRelease(each);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public double Width;
        public double Height;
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

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint Send(nint receiver, nint selector, nint argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);

    /// <summary>A <c>DllImport</c>, as a size is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendSize(nint receiver, nint selector, nint image, Size size);

    [LibraryImport(CoreFoundation)]
    private static partial void CFRelease(nint made);

    [LibraryImport(CoreGraphics, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CGDataProviderCreateWithFilename(string file);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGImageCreateWithPNGDataProvider(nint provider, nint decode, byte interpolate, int intent);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorSpaceCreateDeviceRGB();

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGBitmapContextCreateImage(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGColorCreateSRGB(double red, double green, double blue, double alpha);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSetInterpolationQuality(nint context, int quality);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSaveGState(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextRestoreGState(nint context);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern void CGContextSetShadowWithColor(nint context, Size offset, double blur, nint color);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextSetFillColorWithColor(nint context, nint color);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextAddPath(nint context, nint path);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextFillPath(nint context);

    [LibraryImport(CoreGraphics)]
    private static partial void CGContextClip(nint context);

    [DllImport(CoreGraphics, ExactSpelling = true)]
    private static extern void CGContextDrawImage(nint context, Rect rect, nint image);

    [LibraryImport(CoreGraphics)]
    private static partial nint CGPathCreateMutable();

    [LibraryImport(CoreGraphics)]
    private static partial void CGPathMoveToPoint(nint path, nint transform, double x, double y);

    [LibraryImport(CoreGraphics)]
    private static partial void CGPathAddLineToPoint(nint path, nint transform, double x, double y);

    [LibraryImport(CoreGraphics)]
    private static partial void CGPathCloseSubpath(nint path);
}
