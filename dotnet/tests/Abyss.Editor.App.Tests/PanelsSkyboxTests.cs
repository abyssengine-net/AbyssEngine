using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A Skybox in the inspector: its Image slot, which takes the project's cubemaps alone.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A Skybox's components, as a capture of one drawing <paramref name="image"/> reads them.</summary>
    private static InspectionSnapshot Skybox(List<EntitySnapshot> tree, string image) =>
        new(2, 2, tree.Count, 0, tree,
        [
            new ComponentSnapshot(
                new ComponentId(31),
                SkyboxEditor.Component,
                24,
                true,
                true,
                [new FieldSnapshot("brightness", 8, FieldKind.F32, [1000]), new FieldSnapshot("turn", 12, FieldKind.F32, [0]), new FieldSnapshot("lights_scene", 16, FieldKind.Bool, [1]), new FieldSnapshot("light_intensity", 20, FieldKind.F32, [900])],
                Choices: [new ChoiceSnapshot(new ComponentChoice(SkyboxEditor.Image, []), image)]),
        ]);

    /// <summary>
    /// A Skybox's Image slot lists the project's images imported as a Cubemap and nothing else, and
    /// takes one dropped on it but no other image; a sprite's slot lists every image but those, and
    /// takes none of them dropped.
    /// </summary>
    [Fact]
    public void ASkyboxsSlotTakesCubemapsAloneAndASpritesNone()
    {
        using var folder = new Folders("hero.png", "day.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        AssetDatabase database = editor.Project.Database;
        Assert.True(database.Set("day.png", database.SettingsOf("day.png") with { TextureType = ImportTextureType.Cubemap }));

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(Skybox(tree, "null"));
        Settle(gui, panels);

        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("image-slot"))));
        Assert.Equal(0, editor.History.Count);
        DragTo(gui, panels, Middle(panels, "assets/day.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("image-slot"))));
        Assert.Equal("Undo Skybox.image to day.png", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("image-slot:pick"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("image-slot:day.png"));
        Assert.Null(panels.PlaceOfInspectorItem("image-slot:hero.png"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("image-slot:None"))));
        Assert.Equal("Undo Skybox.image to none", editor.History.UndoName);
        Assert.Equal(2, editor.History.Count);

        editor.Apply(Sprite(tree, """{"shape":"Square"}""", "[64.0,32.0]") with { Sequence = 3 });
        Settle(gui, panels);
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot:pick"))));
        Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot:hero.png"));
        Assert.Null(panels.PlaceOfInspectorItem("sprite-slot:day.png"));
        Press(gui, panels, Key.Escape);

        DragTo(gui, panels, Middle(panels, "assets/day.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot"))));
        Assert.Equal(2, editor.History.Count);
        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Center(Assert.NotNull(panels.PlaceOfInspectorItem("sprite-slot"))));
        Assert.Equal("Undo Sprite.image to hero.png", editor.History.UndoName);
    }
}
