using System.Runtime.InteropServices;

namespace Abyss.Editor.App;

/// <summary>
/// The editor opens a project, or does not start: what it says when it was given none, or one that is
/// not there.
/// </summary>
/// <remarks>
/// <b>Said in a dialog of the platform's</b>, as none of the editor's windows is open yet: a message
/// box on Windows, an alert on a Mac. On Linux, where X11 has no dialog of its own, in the terminal
/// alone, as it is everywhere.
/// </remarks>
internal static partial class Program
{
    /// <summary>What the dialog says to do about it.</summary>
    private const string OpenOne = "Open a project from Abyss Hub, or start the editor with --project and the project's folder.";

    /// <summary>A message box's OK button alone, with the error icon, in front of every other window.</summary>
    private const uint ErrorBox = 0x0 | 0x10 | 0x10000;

    /// <summary>Aware of each monitor's scale, so the box is not drawn small and stretched.</summary>
    private const nint PerMonitorAwareV2 = -4;

    /// <summary>The game <paramref name="launch"/> names, or null where it names none or one that is not there, which is said.</summary>
    private static GameProject? FindGame(Launch launch)
    {
        string why = "No project to open.";
        if (launch.Project is { } asked)
        {
            try
            {
                return GameProject.Find(asked);
            }
            catch (GameProjectException missing)
            {
                why = missing.Message;
            }
        }

        string text = string.Join(Environment.NewLine, [why, .. launch.Problems, string.Empty, OpenOne]);
        Console.Error.WriteLine(text);

        if (OperatingSystem.IsWindows())
        {
            SetThreadDpiAwarenessContext(PerMonitorAwareV2);
            MessageBox(0, text, Title, ErrorBox);
        }
        else if (OperatingSystem.IsMacOS())
        {
            MacAlert.Show(Title, text);
        }

        return null;
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint owner, string text, string caption, uint type);

    [LibraryImport("user32.dll")]
    private static partial nint SetThreadDpiAwarenessContext(nint context);
}
