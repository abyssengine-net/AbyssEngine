using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Player's Web tab: the page a web build plays a game on.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Player's Web tab lists the five pages inside the window, as many in a row as fit and the
    /// rest under them; one picked is written to <c>settings/player.json</c>; Own Page is not picked
    /// while the game has no <c>web/index.html</c>, and is once it has; and the engine badge is
    /// unticked.
    /// </summary>
    [Fact]
    public void PlayersWebSectionPicksThePageAGameIsPlayedOn()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);

        // Its tab clicked, under the shared sections folded away, so it is in sight to click.
        OnEdit(gui, panels, "Edit/Project Settings...");
        foreach (string section in (string[])["identity", "icon"])
        {
            Click(gui, panels, Middle(panels.SettingsPlaces[$"section:{section}"]));
            Settle(gui, panels);
        }

        Click(gui, panels, Middle(panels.SettingsPlaces["tab:Web"]));
        Settle(gui, panels);
        float edge = panels.SettingsPlaces["player-tabs"].Max.X;
        string[] pages = ["minimal", "branded", "framed", "click", "own"];
        Assert.All(pages, page => Assert.True(panels.SettingsPlaces[$"web-page:{page}"].Max.X <= edge + 0.5f, $"{page} runs past the window's edge, {edge}"));
        Assert.True(panels.SettingsPlaces["web-page:own"].Min.Y > panels.SettingsPlaces["web-page:minimal"].Min.Y, "the five fit one row of a window this narrow");

        Click(gui, panels, Middle(panels.SettingsPlaces["web-page:framed"]));
        Assert.Equal(WebPage.Framed, PlayerSettings.Read(folder.Home).WebPage);

        Click(gui, panels, Middle(panels.SettingsPlaces["web-page:own"]));
        Assert.Equal(WebPage.Framed, PlayerSettings.Read(folder.Home).WebPage);
        Directory.CreateDirectory(Path.Combine(folder.Home, PackageFiles.Web));
        File.WriteAllText(Path.Combine(folder.Home, PackageFiles.Web, "index.html"), "<!doctype html>");
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.SettingsPlaces["web-page:own"]));
        Assert.Equal(WebPage.Own, PlayerSettings.Read(folder.Home).WebPage);

        Assert.True(PlayerSettings.Read(folder.Home).WebBadge);
        Click(gui, panels, Middle(panels.SettingsPlaces["web-badge"]));
        Assert.False(PlayerSettings.Read(folder.Home).WebBadge);
    }
}
