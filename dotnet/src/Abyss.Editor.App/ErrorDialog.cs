using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>
/// What the editor says when it cannot go on - given no project, or stopped by a panic in the engine -
/// where none of its own windows can say it.
/// </summary>
/// <remarks>
/// <b>Said in a dialog of the platform's</b>, and on standard error for a terminal: a message box on
/// Windows, an alert on a Mac (<see cref="MacAlert"/>), and on Linux, where X11 has no dialog of its
/// own, KDE's or GNOME's dialog program where the desktop has one (<see cref="LinuxDialog"/>). An
/// editor started from the Hub or a shortcut has no terminal, so without the dialog it would vanish
/// saying nothing.
/// </remarks>
internal static partial class ErrorDialog
{
    /// <summary>A message box's OK button alone, with the error icon, in front of every other window.</summary>
    private const uint ErrorBox = 0x0 | 0x10 | 0x10000;

    /// <summary>Aware of each monitor's scale, so the box is not drawn small and stretched.</summary>
    private const nint PerMonitorAwareV2 = -4;

    /// <summary>Says <paramref name="text"/> on standard error and in a dialog of the platform's titled <paramref name="title"/>, until its OK is clicked.</summary>
    public static void Show(string title, string text)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(text);
        Console.Error.WriteLine(text);

        if (OperatingSystem.IsWindows())
        {
            SetThreadDpiAwarenessContext(PerMonitorAwareV2);
            MessageBox(0, text, title, ErrorBox);
        }
        else if (OperatingSystem.IsMacOS())
        {
            MacAlert.Show(title, text);
        }
        else if (LinuxDialog(title, text, Environment.GetEnvironmentVariable) is { } dialog)
        {
            try
            {
                using Process? shown = Process.Start(dialog);
                shown?.WaitForExit();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Said on standard error already.
            }
        }
    }

    /// <summary>
    /// The dialog program a Linux desktop shows <paramref name="text"/> in: kdialog on KDE, zenity
    /// elsewhere, then the other, whichever is on the path; null for neither, or for no display to
    /// show it on, as a build machine has.
    /// </summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="text">What it says, as it is: no markup.</param>
    /// <param name="environment">The environment's variables: <c>PATH</c>, <c>DISPLAY</c>, <c>WAYLAND_DISPLAY</c>, <c>XDG_CURRENT_DESKTOP</c>.</param>
    internal static ProcessStartInfo? LinuxDialog(string title, string text, Func<string, string?> environment)
    {
        if (environment("DISPLAY") is not { Length: > 0 } && environment("WAYLAND_DISPLAY") is not { Length: > 0 })
        {
            return null;
        }

        bool kde = environment("XDG_CURRENT_DESKTOP") is { } desktop && desktop.Contains("KDE", StringComparison.OrdinalIgnoreCase);
        string[] folders = (environment("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        string[] programs = kde ? ["kdialog", "zenity"] : ["zenity", "kdialog"];
        foreach (string program in programs)
        {
            if (folders.Select(folder => Path.Combine(folder, program)).FirstOrDefault(File.Exists) is not { } found)
            {
                continue;
            }

            var start = new ProcessStartInfo(found) { UseShellExecute = false };
            string[] arguments = program == "kdialog"
                ? ["--title", title, "--error", text]
                : ["--error", "--no-markup", "--title", title, "--text", text];
            foreach (string argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            return start;
        }

        return null;
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
}
