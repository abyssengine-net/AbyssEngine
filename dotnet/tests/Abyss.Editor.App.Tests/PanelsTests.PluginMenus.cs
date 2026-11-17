using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// What plugins put in the editor's menus, as the editor shows it: Tools after the Entity menu, the
/// game's own commands first and each package's under its name, one clicked run; a grayed line
/// where there are none; and the same on a Mac's menu bar, the kinds of entity a package makes with
/// its name in the Entity menu.
/// </summary>
public sealed partial class PanelsTests
{
    /// <summary>Runs what is posted at once, on the world it was given.</summary>
    private sealed class AtOnce(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>A command of the game's own, one of a package in <c>System.Text</c> called Words, and a kind of entity of that package.</summary>
    private static EditorViewModel WithPluginItems(World world, Action ran)
    {
        var editor = new EditorViewModel(new AtOnce(world));
        editor.PluginMenus.Use(
            [
                new EditorMenuItem(EditorMenuPlace.Tools, "Bake All", null, default, (_, _) => ran()),
                new EditorMenuItem(EditorMenuPlace.Tools, "Text/Bake", typeof(System.Text.StringBuilder), default, (_, _) => { }),
                new EditorMenuItem(EditorMenuPlace.Entity, "Roads/Straight Road", typeof(System.Text.StringBuilder), default, (_, _) => { }),
            ],
            [("System.Text", "Words")]);
        return editor;
    }

    private static void OpenTools(GuiRuntime gui, Panels panels)
    {
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMenuItem("Tools"))));
        Settle(gui, panels);
    }

    /// <summary>
    /// Tools lists the game's own commands first, outside any package, then each package's under its
    /// name; a command clicked runs, and one that changed nothing leaves the scene as it was saved.
    /// </summary>
    [Fact]
    public void ToolsListsTheGamesCommandsThenEachPackages()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        int ran = 0;
        EditorViewModel editor = WithPluginItems(world, () => ran++);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OpenTools(gui, panels);
        (Vector2 Min, Vector2 Max) bake = Assert.NotNull(panels.PlaceOfMenuItem("Tools/Bake All"));
        (Vector2 Min, Vector2 Max) words = Assert.NotNull(panels.PlaceOfMenuItem("Tools/Words"));
        Assert.True(bake.Min.Y < words.Min.Y, "the game's own first");
        Assert.Null(panels.PlaceOfMenuItem("Tools/No tools"));

        Click(gui, panels, Center(bake));
        Assert.Equal(1, ran);
        Assert.False(editor.History.Unsaved);
    }

    /// <summary>With nothing put there, Tools says so in one grayed line.</summary>
    [Fact]
    public void ToolsSaysWhenThereAreNone()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var panels = new Panels(Editor());
        Settle(gui, panels);

        OpenTools(gui, panels);
        Assert.NotNull(panels.PlaceOfMenuItem("Tools/No tools"));
    }

    /// <summary>
    /// A Mac's menu bar has Tools after the Entity menu, the same items in it, and the Entity menu has
    /// the kinds a package makes after a line, under its name.
    /// </summary>
    [Fact]
    public void AMacsMenuBarHasTheSamePluginItems()
    {
        using World world = Painting();
        int ran = 0;
        var panels = new Panels(WithPluginItems(world, () => ran++));

        IReadOnlyList<NativeItem> bar = panels.NativeMenuBar();
        NativeItem tools = Assert.Single(bar, menu => menu.Title == "Tools");
        Assert.Equal(bar.ToList().FindIndex(menu => menu.Title == "Entity") + 1, bar.ToList().IndexOf(tools));
        Assert.NotNull(tools.Made);
        IReadOnlyList<NativeItem> items = tools.Made();
        Assert.Equal(["Bake All", "Words"], items.Select(item => item.Title));
        Assert.Equal("Text", Assert.Single(items[1].Items!).Title);
        Assert.Equal("Bake", Assert.Single(items[1].Items![0].Items!).Title);
        Assert.NotNull(items[0].Act);
        items[0].Act!();
        Assert.Equal(1, ran);

        IReadOnlyList<NativeItem> made = bar.Single(menu => menu.Title == "Entity").Made!();
        Assert.True(made[^2].IsSeparator);
        Assert.Equal("Words", made[^1].Title);
        Assert.Equal("Straight Road", Assert.Single(Assert.Single(made[^1].Items!).Items!).Title);
    }
}
