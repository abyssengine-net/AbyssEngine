using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Sorting layers in the editor: a sprite's Sorting Layer list, and the Layers page's Sorting Layers.</summary>
public sealed partial class PanelsTests
{
    /// <summary>
    /// A sprite's Sorting Layer is a list under Pivot of the game's layers by their names: a layer
    /// picked from it is one change, and Add Sorting Layer... under them opens Project Settings at
    /// Sorting Layers.
    /// </summary>
    [Fact]
    public void ASpritesSortingLayerIsAListOfTheGamesLayers()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        SortingLayer front = Assert.IsType<SortingLayer>(editor.Sorting.Add());

        editor.Select(2);
        editor.Apply(Sprite(Tree(), """{"shape":"Square"}""", "null"));
        Settle(gui, panels);

        (Vector2 pivot, _) = Assert.NotNull(panels.PlaceOfMaterialItem("pivot-place"));
        (Vector2 layer, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer"));
        Assert.True(pivot.Y < layer.Y, "Sorting Layer under Pivot");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer:Default"));
        Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer:add"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem($"sorting-layer:{front.Name}"))));
        Assert.Equal(1, editor.History.Count);
        Assert.Contains("layer", editor.History.UndoName, StringComparison.Ordinal);

        Assert.False(panels.SettingsShown);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sorting-layer:add"))));
        Settle(gui, panels);
        Assert.True(panels.SettingsShown);
        Assert.Equal(ProjectSettingsViewModel.LayersCategory, editor.ProjectSettings.Category);
        Assert.Contains($"layer:{front.Name}", panels.SettingsPlaces.Keys);
    }

    /// <summary>
    /// The Layers page's Sorting Layers lists the game's layers, Default first: + adds one, a name typed
    /// over is kept as it is let go of, a row dragged by its handle moves, the bin takes the one picked
    /// away and never Default, and Sort Axis is picked — each written to <c>settings/sorting.json</c>.
    /// </summary>
    [Fact]
    public void ProjectSettingsListsTheSortingLayersAndChangesThem()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);

        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(folder.Root);
        var panels = new Panels(editor);
        Settle(gui, panels);

        OnEdit(gui, panels, "Edit/Project Settings...");
        Click(gui, panels, Middle(panels.SettingsPlaces["category:Layers"]));
        Assert.Contains("layer:Default", panels.SettingsPlaces.Keys);

        Click(gui, panels, Middle(panels.SettingsPlaces["add-layer"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["add-layer"]));
        Assert.Equal(["Default", "New Layer", "New Layer 2"], SortingLayers.Read(folder.Home).Layers.Select(layer => layer.Name));

        // Renamed as it is let go of, not as it is typed.
        Click(gui, panels, Middle(panels.SettingsPlaces["layer:New Layer"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Type(gui, panels, "Front");
        Assert.Equal("New Layer", SortingLayers.Read(folder.Home).Layers[1].Name);
        Press(gui, panels, Key.Enter);
        Assert.Equal(["Default", "Front", "New Layer 2"], SortingLayers.Read(folder.Home).Layers.Select(layer => layer.Name));

        // New Layer 2 dragged above Front: drawn under it now.
        DragTo(gui, panels, Middle(panels.SettingsPlaces["layer-handle:New Layer 2"]), Middle(panels.SettingsPlaces["layer-handle:Front"]) - new Vector2(0f, 4f));
        Assert.Equal(["Default", "New Layer 2", "Front"], SortingLayers.Read(folder.Home).Layers.Select(layer => layer.Name));

        // Default is never moved, nor taken away.
        DragTo(gui, panels, Middle(panels.SettingsPlaces["layer-handle:Default"]), Middle(panels.SettingsPlaces["layer-handle:Front"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["layer-handle:Default"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["remove-layer"]));
        Assert.Equal(["Default", "New Layer 2", "Front"], SortingLayers.Read(folder.Home).Layers.Select(layer => layer.Name));

        Click(gui, panels, Middle(panels.SettingsPlaces["layer-handle:New Layer 2"]));
        Click(gui, panels, Middle(panels.SettingsPlaces["remove-layer"]));
        Assert.Equal(["Default", "Front"], SortingLayers.Read(folder.Home).Layers.Select(layer => layer.Name));

        Assert.Equal(SortAxis.Z, SortingLayers.Read(folder.Home).Axis);
        Click(gui, panels, Middle(panels.SettingsPlaces["axis:Y"]));
        Assert.Equal(SortAxis.Y, SortingLayers.Read(folder.Home).Axis);
    }
}
