namespace Abyss.Editor.App;

/// <summary>
/// The window the editor shows while it opens - building the game and starting the engine, seconds
/// with no window of its own on the screen - saying what it is doing, with a close button that
/// stops it opening. <see cref="SplashLook"/> is how it looks.
/// </summary>
/// <remarks>
/// <para>
/// <b>A window of its own, made before the engine is.</b> The engine the editor runs is the game's
/// library, chosen once the game has built (see <c>AbyssLibrary</c>), so nothing of the engine's can
/// draw until the slowest part is over: the splash is the platform's own window, made with the
/// platform alone, and closed as the editor's window comes up.
/// </para>
/// <para>
/// <b>On Windows, macOS and Linux</b> (<see cref="WindowsSplash"/>, <see cref="MacSplash"/>,
/// <see cref="X11Splash"/>). A Win32 window and an X11 one each run on a thread of their own; an
/// AppKit one is the main thread's, so on a Mac the game's build is run off it while it runs the
/// splash (<see cref="Meanwhile"/>).
/// </para>
/// </remarks>
internal sealed class Splash : IDisposable
{
    private readonly WindowsSplash? _window;
    private readonly MacSplash? _mac;
    private readonly X11Splash? _x11;
    private int _closed;

    private Splash(WindowsSplash window) => _window = window;

    private Splash(MacSplash mac) => _mac = mac;

    private Splash(X11Splash x11) => _x11 = x11;

    /// <summary>
    /// Shows the splash, saying <paramref name="status"/> about <paramref name="game"/>, or nothing;
    /// null where the platform has none yet, or it could not be made.
    /// </summary>
    /// <param name="status">What the editor is doing.</param>
    /// <param name="game">The game it is opening, or null for none.</param>
    /// <param name="stop">What its close button, Escape or the taskbar's Close does: stops the editor opening. Called once: on Windows off the window's thread, on a Mac on the main thread.</param>
    public static Splash? Show(string status, string? game, Action stop)
    {
        ArgumentNullException.ThrowIfNull(stop);

        if (OperatingSystem.IsWindows())
        {
            return WindowsSplash.Open(status, game, Logo, stop) is { } window ? new Splash(window) : null;
        }

        if (OperatingSystem.IsMacOS())
        {
            return MacSplash.Open(status, game, Logo, stop) is { } mac ? new Splash(mac) : null;
        }

        if (OperatingSystem.IsLinux())
        {
            return X11Splash.Open(status, game, Logo, stop) is { } x11 ? new Splash(x11) : null;
        }

        return null;
    }

    /// <summary>
    /// Does <paramref name="work"/> while <paramref name="splash"/> is up, and gives back what it gave: on a Mac on a
    /// thread of its own, the main thread running the splash meanwhile; elsewhere, or with no splash, here and now.
    /// </summary>
    public static T Meanwhile<T>(Splash? splash, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        return OperatingSystem.IsMacOS() && splash?._mac is { } mac ? mac.Meanwhile(work) : work();
    }

    /// <summary>Says what the editor is doing now, and which game, where it is known now.</summary>
    public void Say(string status, string? game = null)
    {
        if (OperatingSystem.IsWindows())
        {
            _window?.Say(status, game);
        }
        else if (OperatingSystem.IsMacOS())
        {
            _mac?.Say(status, game);
        }
        else if (OperatingSystem.IsLinux())
        {
            _x11?.Say(status, game);
        }
    }

    /// <summary>Closes it, as the editor stops opening.</summary>
    public void Dispose() => Close(null);

    /// <summary>
    /// Closes it as the editor's window comes up, giving that window the front where the splash has
    /// it, so the editor does not come up behind whatever was under the splash.
    /// </summary>
    /// <param name="successor">The editor's window, as the platform knows it - an <c>HWND</c>, an <c>NSView</c>, an X11 window's id - or null.</param>
    public void Close(ulong? successor)
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            _window?.Close(successor ?? 0);
        }
        else if (OperatingSystem.IsMacOS())
        {
            _mac?.Close(successor ?? 0);
        }
        else if (OperatingSystem.IsLinux())
        {
            _x11?.Close(successor ?? 0);
        }
    }

    /// <summary>
    /// The logo for a scale, the screen's pixels for each of the design's: the editor's own 128 pixel
    /// one at a scale of one or less, its 256 pixel one above, so it is never drawn bigger than it was
    /// made; null where neither can be read.
    /// </summary>
    internal static PngPicture? Logo(float scale)
    {
        string folder = Path.Combine(Host.EditorAssets, "icons", "logo");
        foreach (string file in scale > 1f ? (string[])["abyss_256.png", "abyss_128.png"] : ["abyss_128.png", "abyss_256.png"])
        {
            try
            {
                if (PngPicture.Read(File.ReadAllBytes(Path.Combine(folder, file))) is { } logo)
                {
                    return logo;
                }
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // The next one, or none.
            }
        }

        return null;
    }
}
