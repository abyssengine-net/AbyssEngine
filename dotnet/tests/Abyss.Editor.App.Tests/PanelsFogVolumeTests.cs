using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A Fog Volume in the inspector: its Density Texture slot, which takes the project's 3D textures alone.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A Fog Volume's components, as a capture of one taking its density from <paramref name="texture"/> reads them.</summary>
    private static InspectionSnapshot FogVolume(List<EntitySnapshot> tree, string texture) =>
        new(2, 2, tree.Count, 0, tree,
        [
            new ComponentSnapshot(
                new ComponentId(32),
                FogVolumeEditor.Component,
                96,
                true,
                true,
                [new FieldSnapshot("density_factor", 16, FieldKind.F32, [0.1]), new FieldSnapshot("absorption", 20, FieldKind.F32, [0.3])],
                Choices: [new ChoiceSnapshot(new ComponentChoice(FogVolumeEditor.DensityTexture, []), texture)]),
        ]);

    /// <summary>
    /// A Fog Volume's Density Texture slot lists the project's images imported as a 3D texture and
    /// nothing else, and takes one dropped on it but no other image; a sprite's slot lists every image
    /// but those, and takes none of them dropped.
    /// </summary>
    [Fact]
    public void AFogVolumesSlotTakes3DTexturesAloneAndASpritesNone()
    {
        using var folder = new Folders("hero.png", "smoke.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.Set("smoke.png", database.SettingsOf("smoke.png") with { Shape = ImportShape.Volume, Columns = 2, Rows = 2 }));

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(FogVolume(tree, "null"));
        Settle(gui, panels);

        const string slot = "density_texture-slot";
        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem(slot))));
        Assert.Equal(0, editor.History.Count);
        DragTo(gui, panels, Middle(panels, "assets/smoke.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem(slot))));
        Assert.Equal("Undo FogVolume.density_texture to smoke.png", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"{slot}:pick"))));
        Assert.NotNull(panels.PlaceOfInspectorItem($"{slot}:smoke.png"));
        Assert.Null(panels.PlaceOfInspectorItem($"{slot}:hero.png"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem($"{slot}:None"))));
        Assert.Equal("Undo FogVolume.density_texture to none", editor.History.UndoName);
        Assert.Equal(2, editor.History.Count);

        editor.Apply(Sprite(tree, """{"shape":"Square"}""", "[64.0,32.0]") with { Sequence = 3 });
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot:pick"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot:hero.png"));
        Assert.Null(panels.PlaceOfInspectorItem("sprite-slot:smoke.png"));
        Press(gui, panels, Key.Escape);

        DragTo(gui, panels, Middle(panels, "assets/smoke.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot"))));
        Assert.Equal(2, editor.History.Count);
    }
}
