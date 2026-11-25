using System.Text;

namespace Abyss.Editor.App;

/// <summary>
/// The editor's desktop entry on Linux, <c>net.nullsoftware.AbyssEditor.desktop</c>: what a desktop knows the editor's
/// windows by, their name and their icon in its taskbar. Written as the editor starts where it is not as it should be.
/// </summary>
/// <remarks>
/// <para>
/// <b>A desktop matches a window to an application by its class</b>, <c>WM_CLASS</c>, which winit makes the
/// executable's name, <c>AbyssEditor</c>, as the splash's is (<see cref="X11Splash"/>): it takes the entry whose
/// <c>StartupWMClass</c> that is (KDE's task manager, <c>libtaskmanager/tasktools.cpp</c>; GNOME Shell's window
/// tracker). A window no entry claims is matched by its process instead, by the systemd scope it runs in, which a
/// process the Hub started shares with the Hub: with no entry, the editor's windows were the Hub's, under its icon.
/// </para>
/// <para>
/// <b>Hidden from menus</b> (<c>NoDisplay</c>), since the editor is opened from the Hub with a project, and started
/// alone asks for one. One entry for every editor on the computer, whose windows' class is the same, naming the one
/// started last.
/// </para>
/// </remarks>
internal static class DesktopEntry
{
    /// <summary>The entry's file: the editor's application id, with a desktop entry's extension.</summary>
    public const string FileName = "net.nullsoftware.AbyssEditor.desktop";

    /// <summary>The class of the editor's windows: its executable's name.</summary>
    public const string WindowClass = "AbyssEditor";

    /// <summary>
    /// Where a person's own desktop entries are: <c>applications</c> in <c>$XDG_DATA_HOME</c>, or in
    /// <c>~/.local/share</c> where it is not set (the XDG Base Directory Specification).
    /// </summary>
    /// <param name="environment">An environment variable's value, or null.</param>
    /// <param name="home">The person's home folder.</param>
    public static string Folder(Func<string, string?> environment, string home)
    {
        ArgumentNullException.ThrowIfNull(environment);
        string? data = environment("XDG_DATA_HOME");
        return Path.Combine(data is { Length: > 0 } && Path.IsPathRooted(data) ? data : Path.Combine(home, ".local", "share"), "applications");
    }

    /// <summary>The entry for the editor at <paramref name="executable"/>, whose icon is the image at <paramref name="icon"/>.</summary>
    public static string Text(string executable, string icon) =>
        new StringBuilder()
            .Append("[Desktop Entry]\n")
            .Append("Type=Application\n")
            .Append("Name=Abyss Editor\n")
            .Append("Comment=The editor of Abyss Engine\n")
            .Append("Exec=").Append(Escaped(Quoted(executable))).Append('\n')
            .Append("Icon=").Append(Escaped(icon)).Append('\n')
            .Append("StartupWMClass=").Append(WindowClass).Append('\n')
            .Append("Categories=Development;\n")
            .Append("Terminal=false\n")
            .Append("NoDisplay=true\n")
            .ToString();

    /// <summary>
    /// Writes the entry for the editor at <paramref name="executable"/> into <paramref name="folder"/>, made where it is
    /// not there, where the file there is not that already: whether it wrote it. Written whole beside it first, then put
    /// in its place, so a desktop reading it never finds half of it.
    /// </summary>
    /// <exception cref="IOException">It could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder may not be written.</exception>
    public static bool Offer(string folder, string executable, string icon)
    {
        string path = Path.Combine(folder, FileName);
        string text = Text(executable, icon);
        if (File.Exists(path) && File.ReadAllText(path) == text)
        {
            return false;
        }

        Directory.CreateDirectory(folder);
        string written = path + ".writing";
        File.WriteAllText(written, text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(written, path, overwrite: true);
        return true;
    }

    /// <summary>
    /// An argument of <c>Exec</c> in double quotes, its own quotes, backticks, dollar signs and backslashes each after a
    /// backslash, and its percent signs doubled, which would be field codes (the Desktop Entry Specification's "The Exec
    /// key").
    /// </summary>
    private static string Quoted(string argument)
    {
        var quoted = new StringBuilder("\"");
        foreach (char letter in argument)
        {
            if (letter is '"' or '`' or '$' or '\\')
            {
                quoted.Append('\\');
            }

            quoted.Append(letter == '%' ? "%%" : letter.ToString());
        }

        return quoted.Append('"').ToString();
    }

    /// <summary>A value as an entry's string is written: its backslashes doubled, and a line's end as <c>\n</c>, which would end the value.</summary>
    private static string Escaped(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal);
}
