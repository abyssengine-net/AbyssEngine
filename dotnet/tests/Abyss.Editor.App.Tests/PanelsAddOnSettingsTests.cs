using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' Add-ons page, where a built game downloads its add-ons from.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The Add-ons page takes a content address typed, kept as its box is let go of, and Check on
    /// Start unticked, each written to <c>settings/addons.json</c>.
    /// </summary>
    [Fact]
    public void ProjectSettingsSetsWhereAddOnsAreDownloadedFrom()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces["category:" + ProjectSettingsViewModel.AddOnsCategory]));
        Click(gui, panels, Middle(panels.SettingsPlaces["addons-address"]));
        Type(gui, panels, "https://cdn.example.com/knight/{platform}/");
        Assert.False(File.Exists(AddOnSettings.FileIn(folder.Home)));
        Press(gui, panels, Key.Enter);
        Assert.Equal("https://cdn.example.com/knight/{platform}/", AddOnSettings.Read(folder.Home).Address);

        Click(gui, panels, Middle(panels.SettingsPlaces["addons-check"]));
        Assert.False(AddOnSettings.Read(folder.Home).CheckOnStart);

        // The Test Server, under it: Serve Add-ons ticked serves the game's builds, its address beside it.
        try
        {
            Assert.DoesNotContain("addons-served", panels.SettingsPlaces.Keys);
            Assert.Contains("addons-speed", panels.SettingsPlaces.Keys);
            Click(gui, panels, Middle(panels.SettingsPlaces["addons-serve"]));
            Settle(gui, panels);
            Assert.True(editor.AddOnSettings.Server.Running);
            Assert.Contains("addons-served", panels.SettingsPlaces.Keys);
            Assert.True(File.Exists(Path.Combine(folder.Home, "cache", AddOnSettingsViewModel.TestingFile)));
            Assert.False(File.Exists(AddressableSettings.FileIn(folder.Home)));
        }
        finally
        {
            editor.AddOnSettings.Dispose();
        }
    }

    /// <summary>
    /// The Game panel's row has whether the game plays with its add-ons after the size it is drawn
    /// at, only where it has add-on groups: Attached at first, and To Download picked from it kept in
    /// the project's cache folder.
    /// </summary>
    [Fact]
    public void TheGamePanelPicksWhetherTheGamePlaysWithItsAddOns()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        EditorViewModel editor = Editor();
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);
        panels.Show(Panels.Game);
        Settle(gui, panels);
        Assert.Contains("GameSize", panels.ToolButtons.Keys);
        Assert.DoesNotContain("GameAddOns", panels.ToolButtons.Keys);

        var groups = new AddressableSettings();
        groups.Add("Levels");
        groups.AddOns.Add("Levels");
        groups.Write(folder.Home);
        Settle(gui, panels);
        (_, Vector2 size) = panels.ToolButtons["GameSize"];
        (Vector2 picker, _) = panels.ToolButtons["GameAddOns"];
        Assert.True(picker.X > size.X, "the add-ons are not after the size");
        Assert.False(editor.AddOnSettings.PlayToDownload);

        Click(gui, panels, Middle(panels.ToolButtons["GameAddOns"]));
        Settle(gui, panels);
        Assert.Contains("GameAddOns:Attached", panels.ToolButtons.Keys);
        Click(gui, panels, Middle(panels.ToolButtons["GameAddOns:ToDownload"]));
        Settle(gui, panels);
        Assert.True(editor.AddOnSettings.PlayToDownload);
        Assert.Contains("\"toDownload\"", File.ReadAllText(Path.Combine(folder.Home, "cache", AddOnSettingsViewModel.TestingFile)), StringComparison.Ordinal);

        Click(gui, panels, Middle(panels.ToolButtons["GameAddOns"]));
        Settle(gui, panels);
        Click(gui, panels, Middle(panels.ToolButtons["GameAddOns:Attached"]));
        Settle(gui, panels);
        Assert.False(editor.AddOnSettings.PlayToDownload);
    }
}
