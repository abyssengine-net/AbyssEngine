using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.Gui;
using Abyss.Editor.Gui.Tests;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>Layers in the editor: an entity's Layer in the Inspector's header, a camera's Culling Mask, and Project Settings' Layers.</summary>
public sealed partial class PanelsTests
{
    /// <summary>An editor on a world and a game whose layer 8 is Player, which makes what the hierarchy makes and says what it made last.</summary>
    private static (EditorViewModel Editor, Func<ulong> Made) Layered(World world, Folders folder)
    {
        SceneId scene = world.CreateScene();
        ulong made = 0;
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => made = SceneFile.Apply(into, document, scene).Entities[0],
        };
        editor.Project.Scan(folder.Root);
        editor.Refresh();
        Assert.True(editor.Layers.HasGame);
        Assert.True(editor.Layers.Rename(8, "Player"));
        return (editor, () => made);
    }

    /// <summary>
    /// The header's Layer is a row under the name, the one it is on shown by number and name: picked
    /// for an entity with nothing under it, it is set; for one with children, it asks whether they go
    /// too - No sets it alone, Yes sets them all, Cancel nothing. Add Layer... opens Project Settings at
    /// Layers.
    /// </summary>
    [Fact]
    public void TheHeaderPutsAnEntityOnALayerAndAsksOfItsChildren()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Func<ulong> made) = Layered(world, folder);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong knight = made();
        editor.Refresh();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, editor.Hierarchy.Entities.Single(row => row.Id == knight)));
        ulong arm = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong lone = made();
        var panels = new Panels(editor);
        editor.Select(lone);
        Shown(editor, gui, panels);

        (Vector2 layerMin, _) = Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"));
        Assert.True(layerMin.Y >= Assert.NotNull(panels.PlaceOfInspectorItem("eye")).Max.Y, "a row under the name");

        // Nothing under it: picked, it is set.
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:0"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:8"))));
        Assert.Equal(8, world.LayerOf(lone));
        Assert.Equal("Undo change layer", editor.History.UndoName);
        Shown(editor, gui, panels);

        // Children: asked under the list, not where the pointer picked the layer, and Cancel
        // changes nothing.
        editor.Select(knight);
        Shown(editor, gui, panels);
        (Vector2 Min, Vector2 Max) list = Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"));
        Click(gui, panels, Center(list));
        Vector2 picked = Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:8")));
        Click(gui, panels, picked);
        Settle(gui, panels);
        Assert.Equal(0, world.LayerOf(knight));
        (Vector2 asked, _) = Assert.NotNull(panels.PlaceOfInspectorItem("layer-children"));
        Assert.True(asked.Y > list.Max.Y && asked.Y < list.Max.Y + 10f, $"just under the list at {list.Max.Y}, not at the pointer at {picked.Y}: {asked.Y}");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("layer-children:cancel"))));
        Settle(gui, panels);
        Assert.Equal((0, 0), (world.LayerOf(knight), world.LayerOf(arm)));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:8"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("layer-children:no"))));
        Assert.Equal((8, 0), (world.LayerOf(knight), world.LayerOf(arm)));
        editor.History.Undo.Execute();
        Shown(editor, gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:8"))));
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("layer-children:yes"))));
        Assert.Equal((8, 8), (world.LayerOf(knight), world.LayerOf(arm)));
        Assert.Equal("Undo change layer of it and its children", editor.History.UndoName);
        Shown(editor, gui, panels);

        Assert.False(panels.SettingsShown);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("entity-layer:add"))));
        Settle(gui, panels);
        Assert.True(panels.SettingsShown);
        Assert.Equal(ProjectSettingsViewModel.LayersCategory, editor.ProjectSettings.Category);
        Assert.Contains("layer-name:8", panels.SettingsPlaces.Keys);
    }

    /// <summary>
    /// A camera's Culling Mask is a list of the layers by name under Nothing and Everything, shown as
    /// Everything as a camera starts: Nothing picked draws none, and each layer ticked is drawn, the
    /// list staying open as they are ticked.
    /// </summary>
    [Fact]
    public void ACamerasCullingMaskIsAListOfTheLayersToTick()
    {
        using var folder = new Folders();
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(folder.Root) });
        world.EnablePainting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Func<ulong> made) = Layered(world, folder);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera, null));
        ulong camera = made();
        var panels = new Panels(editor);
        editor.Select(camera);
        Shown(editor, gui, panels);

        Assert.Equal(LayerMask.Everything, world.CullingMaskOf(camera));

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask:mask"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask:mask:Nothing"))));
        Assert.Equal(LayerMask.Nothing, world.CullingMaskOf(camera));
        Shown(editor, gui, panels);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask:mask"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask:mask:8"))));
        Assert.Equal(LayerMask.Of(8), world.CullingMaskOf(camera));
        Shown(editor, gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("mask:mask:0"))));
        Assert.Equal(LayerMask.Of(0, 8), world.CullingMaskOf(camera));
        editor.History.Undo.Execute();
        Assert.Equal(LayerMask.Of(8), world.CullingMaskOf(camera));
    }

    /// <summary>
    /// Project Settings' Layers lists the 32 layers, Default fixed: a name typed in a layer's
    /// box is kept as it is let go of; one taken is refused, the file as it was; Default takes no name;
    /// emptied, the layer has no name again.
    /// </summary>
    [Fact]
    public void ProjectSettingsNamesTheLayers()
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
        Assert.Contains("section:layers", panels.SettingsPlaces.Keys);
        Assert.Contains("section:sorting-layers", panels.SettingsPlaces.Keys);

        // Named as it is let go of, not as it is typed.
        Click(gui, panels, Middle(panels.SettingsPlaces["layer-name:8"]));
        Type(gui, panels, "Player");
        Assert.Null(LayerSettings.Read(folder.Home).NameOf(8));
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal("Player", LayerSettings.Read(folder.Home).NameOf(8));

        // Taken: refused and said, the file as it was.
        Click(gui, panels, Middle(panels.SettingsPlaces["layer-name:9"]));
        Type(gui, panels, "player");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Null(LayerSettings.Read(folder.Home).NameOf(9));

        // Default's box takes nothing.
        Click(gui, panels, Middle(panels.SettingsPlaces["layer-name:0"]));
        Type(gui, panels, "Ground");
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Equal("Default", LayerSettings.Read(folder.Home).NameOf(0));
        Assert.DoesNotContain("Ground", File.ReadAllText(LayerSettings.FileIn(folder.Home)), StringComparison.Ordinal);

        // Emptied, no name again.
        Click(gui, panels, Middle(panels.SettingsPlaces["layer-name:8"]));
        Keys(gui, panels, GuiInputProbe.Shortcut, Key.A);
        Press(gui, panels, Key.Backspace);
        Press(gui, panels, Key.Enter);
        Settle(gui, panels);
        Assert.Null(LayerSettings.Read(folder.Home).NameOf(8));
    }
}
