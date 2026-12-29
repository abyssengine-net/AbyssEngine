using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>One platform's way of showing a build on the editor's icon.</summary>
internal interface ITaskbarPlatform
{
    /// <summary>Shows <paramref name="progress"/>; false where the platform did not take it.</summary>
    bool Show(TaskbarProgress progress);

    /// <summary>Whether what it showed was lost since it was last asked, so that it is shown again.</summary>
    bool TakeLost();
}

/// <summary>
/// A build's progress on the editor's icon: its taskbar button on Windows, its Dock tile on a Mac, and on Linux its
/// launcher in the docks that follow Unity's launcher entries, such as KDE Plasma's and Ubuntu's. Told every frame,
/// it tells the platform only what changed, in thousandths of the way, so a pack's every file is not a call.
/// </summary>
internal sealed class Taskbar : IDisposable
{
    /// <summary>How finely the way through a build is told.</summary>
    public const int Steps = 1000;

    private readonly ITaskbarPlatform? _platform;

    // Nothing is what every platform shows of a window it has not been told about.
    private TaskbarProgress _shown = TaskbarProgress.None;

    /// <summary>One that shows through <paramref name="platform"/>; through nothing, where it is null.</summary>
    internal Taskbar(ITaskbarPlatform? platform) => _platform = platform;

    /// <summary>
    /// The one for the editor's main window on this platform, once it is made: Windows' taskbar for its window, the
    /// Dock, or the launcher entry of the editor's desktop file; one that shows nothing where the platform has none.
    /// </summary>
    public static Taskbar For(World world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (OperatingSystem.IsWindows())
        {
            return new Taskbar(world.WindowHandle() is (WindowHandleKind.Win32, ulong window) ? WindowsTaskbar.For(unchecked((nint)window)) : null);
        }

        if (OperatingSystem.IsMacOS())
        {
            return new Taskbar(MacMenuBar.OnMainThread ? new MacDockTile() : null);
        }

        if (OperatingSystem.IsLinux())
        {
            return new Taskbar(LinuxLauncher.Open(DesktopEntry.FileName));
        }

        return new Taskbar(null);
    }

    /// <summary>Shows <paramref name="progress"/>, where it differs from what is shown or what was shown was lost.</summary>
    public void Show(TaskbarProgress progress)
    {
        if (_platform is null)
        {
            return;
        }

        TaskbarProgress stepped = progress with { Fraction = MathF.Round(progress.Fraction * Steps) / Steps };
        bool lost = _platform.TakeLost();
        if (stepped == _shown && !lost)
        {
            return;
        }

        // Kept as shown where the platform refused it too: Windows refuses a window whose button is not made yet, and
        // says when it is, which TakeLost passes on.
        _platform.Show(stepped);
        _shown = stepped;
    }

    /// <summary>Takes away what it shows, which a Linux dock would otherwise keep after the editor quits.</summary>
    public void Dispose()
    {
        if (_shown.State is not TaskbarState.None)
        {
            _platform?.Show(TaskbarProgress.None);
            _shown = TaskbarProgress.None;
        }

        (_platform as IDisposable)?.Dispose();
    }
}
