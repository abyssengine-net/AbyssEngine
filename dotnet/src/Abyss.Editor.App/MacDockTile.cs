using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>
/// A build on the editor's Dock tile: while it is under way, the editor's icon with AppKit's bar along its foot,
/// drawn as far as it is or striped while it cannot say; a failure unseen as a badge, which the Dock has where the
/// taskbar of Windows has a red bar. The Dock shows a tile's own view only as drawn when told, so each change is told
/// with <c>display</c>. On the main thread, where the editor's frames run, which AppKit asks of every view.
/// </summary>
[SupportedOSPlatform("macos")]
internal sealed unsafe partial class MacDockTile : ITaskbarPlatform, IDisposable
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    /// <summary>The badge of a failure unseen.</summary>
    private const string FailedBadge = "!";

    private nint _view;
    private nint _bar;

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
            _ = SendByte(_bar, Selector("setIndeterminate:"), progress.State is TaskbarState.Working ? (byte)1 : (byte)0);
            _ = SendDouble(_bar, Selector("setDoubleValue:"), progress.Fraction);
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

    /// <summary>Lets go of the tile's view and its bar.</summary>
    public void Dispose()
    {
        if (_view != 0)
        {
            _ = Send(_bar, Selector("release"));
            _ = Send(_view, Selector("release"));
            _view = 0;
            _bar = 0;
        }
    }

    private static nint Application => Send(Class("NSApplication"), Selector("sharedApplication"));

    /// <summary>The tile's view, made once: the application's icon, as the editor set it, at the tile's size, the bar over it.</summary>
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

        // Along the icon's foot, a tenth in from each side, as tall as AppKit draws a bar of the regular size.
        nint bar = SendRect(Send(Class("NSProgressIndicator"), Selector("alloc")), Selector("initWithFrame:"), new Rect(size.Width * 0.1, size.Height * 0.06, size.Width * 0.8, 20));
        _ = SendDouble(bar, Selector("setMinValue:"), 0);
        _ = SendDouble(bar, Selector("setMaxValue:"), 1);
        _ = Send(view, Selector("addSubview:"), bar);

        _view = view;
        _bar = bar;
        return view;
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

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendByte(nint receiver, nint selector, byte argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendDouble(nint receiver, nint selector, double argument);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendText(nint receiver, nint selector, string argument);

    /// <summary>A <c>DllImport</c>, as a rectangle is passed by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern nint SendRect(nint receiver, nint selector, Rect rect);

    /// <summary>A <c>DllImport</c>, as a size is returned by value.</summary>
    [DllImport(ObjC, EntryPoint = "objc_msgSend", ExactSpelling = true)]
    private static extern Size SendSize(nint receiver, nint selector);
}
