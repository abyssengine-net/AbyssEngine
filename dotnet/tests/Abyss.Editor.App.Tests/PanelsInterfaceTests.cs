using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>The hierarchy's Show the Game's Interface: grayed while the game is edited, asking for its interface as it plays.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// The item at the foot of the hierarchy's menu does nothing while the game is edited; as it
    /// plays, choosing it asks the hierarchy for the game's interface, and choosing it again lets it go.
    /// </summary>
    [Fact]
    public void TheHierarchysMenuAsksForTheGamesInterfaceAsItPlays()
    {
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        var editor = new EditorViewModel(new Nowhere());
        editor.Apply(new InspectionSnapshot(1, 0, 1, 0, [new EntitySnapshot(1, 1, 0, "Cube")], [], null));
        var panels = new Panels(editor);
        Settle(gui, panels);
        Vector2 below = Middle(panels, 1UL) + new Vector2(0f, 120f);

        void Choose()
        {
            RightClick(gui, panels, below);
            ClickAt(gui, panels, Center(Assert.NotNull(panels.PlaceOfHierarchyItem("show-interface"))));
            Press(gui, panels, Key.Escape);
        }

        Choose();
        Assert.False(editor.Hierarchy.ShowInterface, "grayed while the game is edited");

        editor.Play.Report(PlayState.Playing);
        Settle(gui, panels);
        Choose();
        Assert.True(editor.Hierarchy.ShowInterface);
        Choose();
        Assert.False(editor.Hierarchy.ShowInterface);
    }
}
