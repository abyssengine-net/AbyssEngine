using System.Reflection;
using Abyss.Native;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What the editor says when it cannot go on, in a dialog of the platform's: why a panic in the engine
/// stopped it, and which dialog program a Linux desktop shows that in.
/// </summary>
public sealed class ErrorDialogTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-alert-{Guid.NewGuid():N}");

    public ErrorDialogTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    // What the engine throws as a panic poisons the world, as its loop reports it.
    private static AbyssException Panic(int status, string detail) =>
        (AbyssException)Activator.CreateInstance(
            typeof(AbyssException),
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            [status, "abyss_world_run_frame_loop", detail],
            null)!;

    /// <summary>
    /// A panic in the engine ends the loop with the panic's exit code and gives why, to be said once the
    /// world is gone: that nothing was saved, and the panic itself; a loop quit gives its own code and
    /// nothing to say, and any other failure is not taken for a panic.
    /// </summary>
    [Fact]
    public void APanicStopsTheEditorSayingWhyAndThatNothingWasSaved()
    {
        Assert.Equal(Program.Panicked, Program.UntilStopped(() => throw Panic(AbyssStatus.Poisoned, "an orbit cannot be added to Doomed"), out string? why));
        Assert.NotNull(why);
        Assert.Contains("The editor stopped: the engine panicked", why, StringComparison.Ordinal);
        Assert.Contains("What was not saved is lost.", why, StringComparison.Ordinal);
        Assert.Contains("an orbit cannot be added to Doomed", why, StringComparison.Ordinal);

        Assert.Equal(Program.Panicked, Program.UntilStopped(() => throw Panic(AbyssStatus.Panic, "in Bevy's own frame"), out why));
        Assert.Contains("in Bevy's own frame", why, StringComparison.Ordinal);

        Assert.Equal(0, Program.UntilStopped(() => 0, out why));
        Assert.Null(why);

        Assert.Throws<InvalidOperationException>(() => Program.UntilStopped(() => throw new InvalidOperationException("not a panic"), out _));
    }

    /// <summary>
    /// On Windows the editor's program asks for version 6 of the common controls, so its message box
    /// is drawn in the system's own look rather than the classic one, and still runs as whoever started it.
    /// </summary>
    [Fact]
    public void OnWindowsTheBoxIsDrawnInTheSystemsOwnLook()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        string program = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "AbyssEditor.exe")));
        Assert.Contains("name=\"Microsoft.Windows.Common-Controls\" version=\"6.0.0.0\"", program, StringComparison.Ordinal);
        Assert.Contains("level=\"asInvoker\"", program, StringComparison.Ordinal);
    }

    /// <summary>
    /// On Linux the dialog is KDE's kdialog on KDE and GNOME's zenity elsewhere, the other where only it is
    /// there, each told the text as it is; with neither, or with no display to show one on, there is none.
    /// </summary>
    [Fact]
    public void ALinuxDesktopShowsItInItsOwnDialogProgram()
    {
        string both = Path.Combine(_folder, "both");
        string onlyKde = Path.Combine(_folder, "kde");
        Directory.CreateDirectory(both);
        Directory.CreateDirectory(onlyKde);
        File.WriteAllText(Path.Combine(both, "kdialog"), string.Empty);
        File.WriteAllText(Path.Combine(both, "zenity"), string.Empty);
        File.WriteAllText(Path.Combine(onlyKde, "kdialog"), string.Empty);

        Func<string, string?> Desktop(string? desktop, string path, string? display = ":0", string? wayland = null) => name => name switch
        {
            "XDG_CURRENT_DESKTOP" => desktop,
            "PATH" => path,
            "DISPLAY" => display,
            "WAYLAND_DISPLAY" => wayland,
            _ => null,
        };

        System.Diagnostics.ProcessStartInfo kde = ErrorDialog.LinuxDialog("AbyssEngine 0.8.0", "it <stopped>", Desktop("KDE", Path.Combine(_folder, "nowhere") + Path.PathSeparator + both))!;
        Assert.Equal(Path.Combine(both, "kdialog"), kde.FileName);
        Assert.Equal(["--title", "AbyssEngine 0.8.0", "--error", "it <stopped>"], kde.ArgumentList);

        System.Diagnostics.ProcessStartInfo gnome = ErrorDialog.LinuxDialog("AbyssEngine 0.8.0", "it <stopped>", Desktop("ubuntu:GNOME", both, display: null, wayland: "wayland-0"))!;
        Assert.Equal(Path.Combine(both, "zenity"), gnome.FileName);
        Assert.Equal(["--error", "--no-markup", "--title", "AbyssEngine 0.8.0", "--text", "it <stopped>"], gnome.ArgumentList);

        Assert.Equal(Path.Combine(onlyKde, "kdialog"), ErrorDialog.LinuxDialog("t", "x", Desktop("GNOME", onlyKde))!.FileName);
        Assert.Null(ErrorDialog.LinuxDialog("t", "x", Desktop("KDE", Path.Combine(_folder, "nothing"))));
        Assert.Null(ErrorDialog.LinuxDialog("t", "x", Desktop("KDE", both, display: null)));
    }
}
