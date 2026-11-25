namespace Abyss.Editor.App.Tests;

/// <summary>The editor's desktop entry on Linux: where it goes, what it says, and that it is written only where it is not already.</summary>
public sealed class DesktopEntryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "abyss-desktop-entry-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>In <c>$XDG_DATA_HOME</c>'s applications where it is set to a full path, and in <c>~/.local/share</c>'s otherwise.</summary>
    [Fact]
    public void ItGoesWhereAPersonsOwnEntriesAre()
    {
        string home = Path.Combine(_root, "home");
        string data = Path.Combine(_root, "data");
        Assert.Equal(Path.Combine(data, "applications"), DesktopEntry.Folder(name => name == "XDG_DATA_HOME" ? data : null, home));
        Assert.Equal(Path.Combine(home, ".local", "share", "applications"), DesktopEntry.Folder(_ => null, home));
        Assert.Equal(Path.Combine(home, ".local", "share", "applications"), DesktopEntry.Folder(_ => "", home));
        Assert.Equal(Path.Combine(home, ".local", "share", "applications"), DesktopEntry.Folder(_ => "relative/data", home));
    }

    /// <summary>
    /// It names the editor, claims its windows' class, is hidden from menus, and runs the editor at its path quoted as
    /// the specification asks, whatever is in the path: quotes, dollar signs and backslashes escaped, percent signs doubled.
    /// </summary>
    [Fact]
    public void ItClaimsTheEditorsWindowsAndQuotesItsPath()
    {
        string text = DesktopEntry.Text("/home/deck/Abyss $1/100% \"new\"/AbyssEditor", "/home/deck/Abyss/assets/icons/logo/abyss_256.png");
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("[Desktop Entry]", lines[0]);
        Assert.Contains("Type=Application", lines);
        Assert.Contains("Name=Abyss Editor", lines);
        Assert.Contains("StartupWMClass=AbyssEditor", lines);
        Assert.Contains("NoDisplay=true", lines);
        Assert.Contains("Icon=/home/deck/Abyss/assets/icons/logo/abyss_256.png", lines);
        Assert.Contains("Exec=\"/home/deck/Abyss \\\\$1/100%% \\\\\"new\\\\\"/AbyssEditor\"", lines);
    }

    /// <summary>Written where there is none, made its folder; not again where it is as it should be; again where it names another editor; nothing left beside it.</summary>
    [Fact]
    public void ItIsWrittenOnlyWhereItIsNotAsItShouldBe()
    {
        string folder = Path.Combine(_root, "applications");
        string path = Path.Combine(folder, DesktopEntry.FileName);

        Assert.True(DesktopEntry.Offer(folder, "/opt/abyss/0.7.1/AbyssEditor", "/opt/abyss/0.7.1/logo.png"));
        Assert.Equal(DesktopEntry.Text("/opt/abyss/0.7.1/AbyssEditor", "/opt/abyss/0.7.1/logo.png"), File.ReadAllText(path));

        DateTime written = File.GetLastWriteTimeUtc(path).AddMinutes(-5);
        File.SetLastWriteTimeUtc(path, written);
        Assert.False(DesktopEntry.Offer(folder, "/opt/abyss/0.7.1/AbyssEditor", "/opt/abyss/0.7.1/logo.png"));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));

        Assert.True(DesktopEntry.Offer(folder, "/opt/abyss/0.7.2/AbyssEditor", "/opt/abyss/0.7.2/logo.png"));
        Assert.Contains("Exec=\"/opt/abyss/0.7.2/AbyssEditor\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(DesktopEntry.FileName, Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
    }
}
