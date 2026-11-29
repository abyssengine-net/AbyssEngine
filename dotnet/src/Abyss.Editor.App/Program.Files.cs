using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App;

/// <summary>Files and folders opened outside the editor: in a code editor, a browser or the file manager.</summary>
internal static partial class Program
{
    /// <summary>
    /// Opens a file in the code editor at <paramref name="line"/>, where the code editor can be told a
    /// line: Visual Studio Code, by the command its installer puts on the path. Anywhere else, the
    /// file is opened as <see cref="OpenInEditor"/> opens it, at its top.
    /// </summary>
    private static void OpenAtLine(Notice notice, string path, int line)
    {
        string? code = CodeCommand();
        if (code is null)
        {
            OpenInEditor(notice, path);
            return;
        }

        try
        {
            var start = OperatingSystem.IsWindows()
                ? new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", code, "--goto", $"{path}:{line}" } }
                : new System.Diagnostics.ProcessStartInfo(code) { ArgumentList = { "--goto", $"{path}:{line}" } };
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(start);
            notice.Say($"opened {Path.GetFileName(path)} at line {line}");
        }
        catch (System.ComponentModel.Win32Exception)
        {
            OpenInEditor(notice, path);
        }
    }

    /// <summary>Opens a page of the website in the browser somebody uses.</summary>
    private static void OpenInBrowser(Notice notice, Uri address)
    {
        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException)
        {
            // In the log whole, so it can be copied into a browser by hand.
            Log.Write(LogSeverity.Warning, "account", $"the browser could not be opened, so open this page in one: {address.AbsoluteUri} ({error.Message})");
            notice.Say("The browser could not be opened: the page to open is in Logs.");
        }
    }

    /// <summary>Visual Studio Code's command, where its installer put it on the path; null elsewhere.</summary>
    private static string? CodeCommand() => (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
        .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Select(folder => Path.Combine(folder.Trim('"'), OperatingSystem.IsWindows() ? "code.cmd" : "code"))
        .FirstOrDefault(File.Exists);

    /// <summary>
    /// Opens a script of the game's page in a code editor, never running it: in Visual Studio Code
    /// where its command is on the path, and on Windows elsewhere by the file's Edit, which opens its
    /// text - Open, what a double-click in Explorer does, hands a <c>.js</c> file to Windows Script
    /// Host, which runs it - or Open With where nothing edits it.
    /// </summary>
    private static void OpenAsText(Notice notice, string path)
    {
        string name = Path.GetFileName(path);
        if (CodeCommand() is { } code)
        {
            try
            {
                var start = OperatingSystem.IsWindows()
                    ? new System.Diagnostics.ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", code, path } }
                    : new System.Diagnostics.ProcessStartInfo(code) { ArgumentList = { path } };
                start.UseShellExecute = false;
                start.CreateNoWindow = true;
                using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(start);
                notice.Say($"opened {name}");
                return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Opened as Windows edits it, below.
            }
        }

        if (!OperatingSystem.IsWindows())
        {
            Opened(notice, path, name);
            return;
        }

        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "edit" });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name}");
            notice.Say($"opened {name}");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            AskWhatOpens(notice, path, name);
        }
    }

    /// <summary>
    /// Opens a script or shader in the program the system opens its kind of file with, and says so, or
    /// says why it could not.
    /// </summary>
    /// <remarks>
    /// A script or shader double-clicked in the Project panel opens in a code editor. There is no
    /// preference for one yet, so it is the system's choice for the file, started through the system's
    /// shell. A file type nothing opens yet (a shader on a machine that has never seen <c>.wesl</c>) is
    /// Windows' error 1155, no association, and then Windows asks which program should open it, as its
    /// own file manager does; the chosen program opens it and every later file of its kind.
    /// </remarks>
    private static void OpenInEditor(Notice notice, string path)
    {
        string name = Path.GetFileName(path);
        if (AssetShelf.FlavorOf(path) == AssetFlavor.WebScript)
        {
            OpenAsText(notice, path);
            return;
        }

        Opened(notice, path, name);
    }

    /// <summary>Opens a file as the system opens one of its kind; asks which program opens it where none is chosen.</summary>
    private static void Opened(Notice notice, string path, string name)
    {
        try
        {
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name}");
            notice.Say($"opened {name}");
        }
        catch (System.ComponentModel.Win32Exception error) when (OperatingSystem.IsWindows() && error.NativeErrorCode == NoAssociation)
        {
            AskWhatOpens(notice, path, name);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>Windows' error for a file of a kind no program is chosen to open (<c>ERROR_NO_ASSOCIATION</c>).</summary>
    private const int NoAssociation = 1155;

    /// <summary>Asks Windows which program should open a file of a kind none does yet: its Open With.</summary>
    private static void AskWhatOpens(Notice notice, string path, string name)
    {
        try
        {
            using System.Diagnostics.Process? asked = System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true, Verb = "openas" });
            string what = $"no program opens {Path.GetExtension(path)} files yet, so Windows asks which should open {name}";
            Log.Write(LogSeverity.Info, ProjectSource, what);
            notice.Say(what);
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened: no program opens {Path.GetExtension(path)} files, and {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>
    /// Shows a file or a folder in the platform's file manager, picked in the folder it is in, and
    /// says so, or says why it could not: Explorer's <c>/select</c>, Finder's <c>open -R</c>, and
    /// elsewhere the folder it is in, opened.
    /// </summary>
    private static void Reveal(Notice notice, string path)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));

        try
        {
            System.Diagnostics.ProcessStartInfo start;
            if (OperatingSystem.IsWindows())
            {
                // Explorer reads its switch and the path as one argument, the path quoted after the
                // comma, and answers 1 whether it showed it or not; so it is started and not asked.
                start = new System.Diagnostics.ProcessStartInfo("explorer.exe") { Arguments = $"/select,\"{path}\"" };
            }
            else if (OperatingSystem.IsMacOS())
            {
                start = new System.Diagnostics.ProcessStartInfo("open") { ArgumentList = { "-R", path } };
            }
            else
            {
                start = new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { Path.GetDirectoryName(path) ?? path } };
            }

            using System.Diagnostics.Process? shown = System.Diagnostics.Process.Start(start);
            Log.Write(LogSeverity.Info, ProjectSource, $"showed {name} in the file manager");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be shown in the file manager: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }

    /// <summary>
    /// Opens a folder in the platform's file manager - Explorer, Finder, or the desktop's own - as
    /// <see cref="Reveal"/> shows a file in its folder, saying where it could not.
    /// </summary>
    private static void OpenFolder(Notice notice, string folder)
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
        try
        {
            string manager = OperatingSystem.IsWindows() ? "explorer.exe" : OperatingSystem.IsMacOS() ? "open" : "xdg-open";
            using System.Diagnostics.Process? opened = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(manager) { ArgumentList = { folder } });
            Log.Write(LogSeverity.Info, ProjectSource, $"opened {name} in the file manager");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception
            or InvalidOperationException or PlatformNotSupportedException or IOException)
        {
            string what = $"{name} could not be opened in the file manager: {error.Message}";
            Log.Write(LogSeverity.Warning, ProjectSource, what);
            notice.Say(what);
        }
    }
}
