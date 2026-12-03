using System.Numerics;
using Abyss.Core;
using Abyss.Editor.Gui;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>A sprite in the inspector: its section's rows, drawn and used.</summary>
public sealed partial class PanelsTests
{
    /// <summary>A sprite's components, as a capture of one drawing <paramref name="image"/> at <paramref name="size"/> reads them.</summary>
    private static InspectionSnapshot Sprite(List<EntitySnapshot> tree, string image, string size) =>
        new(2, 2, tree.Count, 0, tree,
        [
            new ComponentSnapshot(
                new ComponentId(21),
                "Sprite",
                96,
                true,
                true,
                [new FieldSnapshot("flip_x", 0, FieldKind.Bool, [0]), new FieldSnapshot("flip_y", 1, FieldKind.Bool, [1])],
                Choices:
                [
                    new ChoiceSnapshot(new ComponentChoice("color", [new ChoiceVariant("Srgba", """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}""")]), """{"Srgba":{"red":1.0,"green":1.0,"blue":1.0,"alpha":1.0}}"""),
                    new ChoiceSnapshot(
                        new ComponentChoice("image_mode", [new ChoiceVariant("Auto", "\"Auto\""), new ChoiceVariant("Scale", "{\"Scale\":\"FillCenter\"}"), new ChoiceVariant("Sliced", null), new ChoiceVariant("Tiled", null)]),
                        "\"Auto\""),
                    new ChoiceSnapshot(new ComponentChoice("image", []), image),
                ]),
            new ComponentSnapshot(
                new ComponentId(22),
                "Anchor",
                8,
                true,
                true,
                [new FieldSnapshot("0.x", 0, FieldKind.F32, [0]), new FieldSnapshot("0.y", 4, FieldKind.F32, [0])]),
            new ComponentSnapshot(
                new ComponentId(23),
                "SortingOrder",
                8,
                true,
                true,
                [new FieldSnapshot("layer", 0, FieldKind.U32, [0]), new FieldSnapshot("order", 4, FieldKind.I32, [0])],
                Hints: [new FieldHint("layer") { SortingLayer = true }]),
            new ComponentSnapshot(
                new ComponentId(24),
                "SpriteSize",
                12,
                true,
                true,
                [],
                Choices: [new ChoiceSnapshot(new ComponentChoice("size", [new ChoiceVariant("None", "null")]), size)]),
        ])
        {
            SpriteSize = new Vector2(128, 64),
        };

    /// <summary>
    /// A sprite's Material is a slot under its Image, listing the material files running a sprite's
    /// shader and no other; one picked is given as one change. What Bevy draws the sprite with - its
    /// square mesh and its material - is not shown, nor said to be not shown.
    /// </summary>
    [Fact]
    public void ASpritesMaterialIsASlotUnderItsImage()
    {
        using var folder = new Folders("fx/");
        string shaders = Directory.CreateDirectory(Path.Combine(folder.Home, "shaders")).FullName;
        File.WriteAllText(Path.Combine(shaders, "flash.wesl"), ShaderTemplates.Sprite);
        File.WriteAllText(Path.Combine(shaders, "glow.wesl"), ShaderTemplates.Unlit);
        File.WriteAllText(Path.Combine(folder.Root, "fx", "flash.mat"), """{"abyssMaterial": 1, "shader": "shaders/flash.wesl"}""");
        File.WriteAllText(Path.Combine(folder.Root, "fx", "glow.mat"), """{"abyssMaterial": 1, "shader": "shaders/glow.wesl"}""");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        editor.Project.Scan(folder.Root, AssetDatabase.Open(folder.Root), ["scripts", "shaders"]);
        editor.Project.ShadersFolder = "shaders";
        Assert.Equal(["fx/flash.mat"], editor.Project.SpriteMaterials);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        InspectionSnapshot sprite = Sprite(tree, """{"shape":"Square"}""", "null");
        editor.Apply(sprite with
        {
            Components =
            [
                .. sprite.Components,
                new ComponentSnapshot(
                    new ComponentId(25),
                    SpriteEditor.MaterialComponent,
                    8,
                    true,
                    true,
                    [],
                    Choices: [new ChoiceSnapshot(new ComponentChoice(SpriteMaterialRow.Path, []), "null")]),
                new ComponentSnapshot(new ComponentId(26), "Mesh2d", 8, false, false, []),
                new ComponentSnapshot(new ComponentId(27), "MeshMaterial2d<SpriteMeshMaterial>", 8, false, false, []),
            ],
        });
        Settle(gui, panels);

        Assert.Empty(editor.Inspector.Unshown);
        Assert.DoesNotContain(editor.Inspector.Sections, section => section.Title is "Mesh2d" or "MeshMaterial2d<SpriteMeshMaterial>");
        (Vector2 image, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot"));
        (Vector2 material, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sprite-material-slot"));
        (Vector2 width, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sprite-width"));
        Assert.True(image.Y < material.Y && material.Y < width.Y, "Material under Image, above Size");

        Centered(panels, "sprite-material-slot:pick");
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-material-slot:pick"))));
        Assert.Null(panels.PlaceOfMaterialItem("sprite-material-slot:fx/glow.mat"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-material-slot:fx/flash.mat"))));
        Assert.Equal("Undo SpriteShading.material to fx/flash.mat", editor.History.UndoName);
    }

    /// <summary>
    /// A sprite's section is drawn in its rows - Image as a slot, Color, Flip as two ticks, Draw Mode
    /// by a sprite's names, Size and Pivot - and each does what it says: a shape picked into the slot
    /// and an image dropped on it, a tick switched, a place picked from Pivot's list, and the image's
    /// size given back from Size's menu.
    /// </summary>
    [Fact]
    public void ASpritesSectionIsDrawnInRowsAndUsed()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);

        editor.Select(2);
        List<EntitySnapshot> tree = Tree();
        editor.Apply(Sprite(tree, """{"shape":"Square"}""", "[64.0,32.0]"));
        Settle(gui, panels);

        foreach (string place in new[] { "sprite-slot", "tick:flip_x", "tick:flip_y", "choice:image_mode", "sprite-width", "sprite-height", "pivot-place" })
        {
            Assert.NotNull(panels.PlaceOfMaterialItem(place));
        }

        Centered(panels, "sprite-slot:pick");
        (Vector2 slot, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot"));
        (Vector2 width, _) = Assert.NotNull(panels.PlaceOfMaterialItem("sprite-width"));
        (Vector2 pivot, _) = Assert.NotNull(panels.PlaceOfMaterialItem("pivot-place"));
        Assert.True(slot.Y < width.Y && width.Y < pivot.Y, "Image first, Size after it, Pivot last");

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot:pick"))));
        Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot:Hexagon"));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot:Circle"))));
        Assert.Equal("Undo Sprite.image to Circle", editor.History.UndoName);

        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-slot"))));
        Assert.Equal("Undo Sprite.image to hero.png", editor.History.UndoName);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("tick:flip_x"))));
        Assert.Equal(3, editor.History.Count);

        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("pivot-place"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("pivot:Bottom"))));
        Assert.Equal(4, editor.History.Count);

        RightClick(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-width"))));
        Click(gui, panels, Center(Assert.NotNull(panels.PlaceOfMaterialItem("sprite-image-size"))));
        Assert.Equal("Undo SpriteSize.size to the image's", editor.History.UndoName);
        Assert.Equal(5, editor.History.Count);
    }

    /// <summary>
    /// An image dragged from the Project panel and let go of over the Scene panel makes a sprite
    /// drawing it, where the camera turns about in the 3D view; let go of on a row of the hierarchy,
    /// under that row's entity; and under the rows, at the top.
    /// </summary>
    [Fact]
    public void AnImageLetGoOfInTheSceneOrTheHierarchyMakesASprite()
    {
        using var folder = new Folders("hero.png");
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        var made = new List<CreateChange>();
        editor.Hierarchy.Edits.Changed += change =>
        {
            if (change is CreateChange created)
            {
                made.Add(created);
            }
        };
        List<EntitySnapshot> tree = [new(2, 2, 0, "Grid"), new(3, 3, 0, "Cube", 2), new(4, 4, 0, "Camera")];
        editor.Apply(new InspectionSnapshot(99, 0, tree.Count, 0, tree, []));
        Settle(gui, panels);

        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Middle(panels, 2));
        CreateChange under = Assert.Single(made);
        Assert.Equal(("hero", 2UL), (under.Called, under.To.Parent));
        Assert.Equal("""{"image":"hero.png"}""", under.What.Image);

        (_, Vector2 last) = Place(panels, tree[^1].Id);
        DragTo(gui, panels, Middle(panels, "assets/hero.png"), new Vector2(NameX, last.Y + 40f));
        Assert.Equal(2, made.Count);
        Assert.Equal(0UL, made[^1].To.Parent);

        DragTo(gui, panels, Middle(panels, "assets/hero.png"), Center(panels.ViewPlace));
        Assert.Equal(3, made.Count);
        Assert.Equal((0UL, editor.Scene.Camera.TargetPivot), (made[^1].To.Parent, made[^1].What.Position));
    }

    /// <summary>
    /// A localized image dragged from the Project panel makes a sprite drawing it as an image does:
    /// let go of on a row of the hierarchy, under that row's entity; under the rows, at the top; and
    /// over the Scene panel.
    /// </summary>
    [Fact]
    public void ALocalizedImageLetGoOfInTheSceneOrTheHierarchyMakesASprite()
    {
        using var folder = new Folders("hero.png");
        AssetGuid hero = AssetDatabase.Open(folder.Root).IdOf("hero.png");
        File.WriteAllText(Path.Combine(folder.Root, "hero.localized"), new LocalizedAsset(new LocalizedFile("hero.png", hero)).ToJson());
        using World world = Painting();
        using GuiRuntime gui = Start(world);
        (EditorViewModel editor, Panels panels) = Browsing(gui, folder, []);
        var made = new List<CreateChange>();
        editor.Hierarchy.Edits.Changed += change =>
        {
            if (change is CreateChange created)
            {
                made.Add(created);
            }
        };
        List<EntitySnapshot> tree = [new(2, 2, 0, "Grid"), new(3, 3, 0, "Camera")];
        editor.Apply(new InspectionSnapshot(99, 0, tree.Count, 0, tree, []));
        Settle(gui, panels);

        DragTo(gui, panels, Middle(panels, "assets/hero.localized"), Middle(panels, 2));
        CreateChange under = Assert.Single(made);
        Assert.Equal(("hero", 2UL), (under.Called, under.To.Parent));
        Assert.Equal("""{"image":"hero.localized"}""", under.What.Image);

        (_, Vector2 last) = Place(panels, tree[^1].Id);
        DragTo(gui, panels, Middle(panels, "assets/hero.localized"), new Vector2(NameX, last.Y + 40f));
        Assert.Equal((2, 0UL), (made.Count, made[^1].To.Parent));

        DragTo(gui, panels, Middle(panels, "assets/hero.localized"), Center(panels.ViewPlace));
        Assert.Equal(3, made.Count);
        Assert.Equal(("""{"image":"hero.localized"}""", 0UL), (made[^1].What.Image, made[^1].To.Parent));
    }
}
