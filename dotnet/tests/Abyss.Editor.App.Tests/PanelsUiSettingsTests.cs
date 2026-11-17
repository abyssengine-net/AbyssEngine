using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Project Settings' UI page: how documents are scaled from the screen they are laid out for.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// Match, dragged from Height to Width and let go, is kept where it was let go of, and written to
    /// the game's settings: the slider writes nothing in the frame it is let go of.
    /// </summary>
    [Fact]
    public void TheUiPagesMatchIsKeptWhereItIsLetGo()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        editor.Ui.Open(folder.Home);
        var panels = new Panels(editor);
        Settle(gui, panels);
        Assert.Equal(1f, editor.Ui.MatchHeight);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces[$"category:{ProjectSettingsViewModel.UiCategory}"]));
        (Vector2 min, Vector2 max) = panels.SettingsPlaces["ui-match"];
        float y = (min.Y + max.Y) / 2f;
        CanvasDrag(gui, panels, new Vector2(max.X - 4f, y), new Vector2(min.X - 40f, y));

        Assert.Equal(0f, editor.Ui.MatchHeight);
        Assert.Equal(0f, UiSettings.Read(folder.Home).MatchHeight);

        // And to the middle, between.
        CanvasDrag(gui, panels, new Vector2(min.X + 4f, y), new Vector2((min.X + max.X) / 2f, y));
        Assert.InRange(editor.Ui.MatchHeight, 0.3f, 0.7f);

        // A width typed is kept as the box is let go of by a click elsewhere, as by Enter.
        (Vector2 from, Vector2 to) = panels.SettingsPlaces["ui-reference"];
        Click(gui, panels, new Vector2(from.X + 20f, (from.Y + to.Y) / 2f));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "1280");
        Click(gui, panels, new Vector2(from.X, max.Y + 80f));
        Assert.Equal((1280f, 1080f), (editor.Ui.ReferenceWidth, editor.Ui.ReferenceHeight));
    }
}
