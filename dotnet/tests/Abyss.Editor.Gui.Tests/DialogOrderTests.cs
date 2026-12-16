using System.Runtime.InteropServices;

namespace Abyss.Editor.Gui.Tests;

/// <summary>
/// On Windows a dialog's window is kept in front of the editor's windows behind it, whichever was shown last:
/// <see cref="Desktop.PutBehind"/>, with real windows of the system's, never shown.
/// </summary>
/// <remarks>
/// A torn-off panel with a frame of its own is shown frames after it was asked for, in front of the other
/// windows of the main window's, and so in front of a dialog opened as the editor starts. Hidden windows are
/// in the system's order as shown ones are, and nothing is seen or given the keyboard.
/// </remarks>
public sealed partial class DialogOrderTests
{
    [Fact]
    public void AWindowBehindShownAfterTheDialogIsPutBackBehindIt()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var windows = new Windows();
        nint main = windows.Make(owner: 0);
        nint dialog = windows.Make(main);
        nint panel = windows.Make(main);
        Assert.True(InFront(panel, dialog));

        Assert.Equal(1, Desktop.PutBehind((ulong)dialog, new HashSet<ulong> { (ulong)main, (ulong)panel }));

        Assert.True(InFront(dialog, panel));
        Assert.Equal(0, Desktop.PutBehind((ulong)dialog, new HashSet<ulong> { (ulong)main, (ulong)panel }));
    }

    [Fact]
    public void WindowsPutBehindKeepTheirOrderAndTheRestStayInFront()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var windows = new Windows();
        nint main = windows.Make(owner: 0);
        nint dialog = windows.Make(main);
        nint first = windows.Make(main);
        nint second = windows.Make(main);
        // The dialog's own list, which stays usable in front of it.
        nint list = windows.Make(main);

        Assert.Equal(2, Desktop.PutBehind((ulong)dialog, new HashSet<ulong> { (ulong)main, (ulong)first, (ulong)second }));

        Assert.True(InFront(list, dialog));
        Assert.True(InFront(dialog, second));
        Assert.True(InFront(second, first));
    }

    [Fact]
    public void ATopmostWindowBehindStaysTopmost()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var windows = new Windows();
        nint main = windows.Make(owner: 0);
        nint dialog = windows.Make(main);
        nint topmost = windows.Make(main, Topmost);

        Assert.Equal(0, Desktop.PutBehind((ulong)dialog, new HashSet<ulong> { (ulong)main, (ulong)topmost }));
        Assert.True((GetWindowLongPtrW(topmost, ExtendedStyle) & Topmost) != 0);
    }

    /// <summary>
    /// Whether <paramref name="front"/> is anywhere in front of <paramref name="back"/>: another program's
    /// window can come between them at any time.
    /// </summary>
    private static bool InFront(nint front, nint back)
    {
        for (nint above = GetWindow(back, PreviousWindow); above != 0; above = GetWindow(above, PreviousWindow))
        {
            if (above == front)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Windows made for one test, never shown, destroyed with it, the last made first.</summary>
    private sealed class Windows : IDisposable
    {
        private readonly List<nint> _made = [];

        /// <summary>A hidden window, owned by <paramref name="owner"/> unless it is zero, in front of every other it owns.</summary>
        public nint Make(nint owner, uint extendedStyle = 0)
        {
            nint made = CreateWindowExW(extendedStyle, "STATIC", "", owner == 0 ? 0 : Popup, 0, 0, 10, 10, owner, 0, 0, 0);
            Assert.NotEqual(0, made);
            _made.Add(made);
            return made;
        }

        public void Dispose()
        {
            for (int at = _made.Count - 1; at >= 0; at--)
            {
                DestroyWindow(_made[at]);
            }
        }
    }

    /// <summary><c>GW_HWNDPREV</c>: the window right in front of one.</summary>
    private const uint PreviousWindow = 3;

    /// <summary><c>GWL_EXSTYLE</c>.</summary>
    private const int ExtendedStyle = -20;

    /// <summary><c>WS_EX_TOPMOST</c>.</summary>
    private const uint Topmost = 0x8;

    /// <summary><c>WS_POPUP</c>: a window of its own, owned rather than inside its owner.</summary>
    private const uint Popup = 0x80000000;

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(
        uint extendedStyle,
        string className,
        string title,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [LibraryImport("user32.dll")]
    private static partial int DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindow(nint window, uint relation);

    [LibraryImport("user32.dll")]
    private static partial nint GetWindowLongPtrW(nint window, int index);
}
