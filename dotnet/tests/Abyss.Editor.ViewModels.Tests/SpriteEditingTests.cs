using System.Numerics;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Sprites in the editor: made from the 2D Object menu and from an image let go of over the Scene
/// panel or the hierarchy, shown and changed in their section of the inspector - Image, Material, Color, Flip,
/// Draw Mode, Size and Pivot - and kept in a scene by what they draw.
/// </summary>
public sealed class SpriteEditingTests : IDisposable
{
    private readonly List<World> _worlds = [];

    /// <summary>The repository's own assets, which hold an image that really is one.</summary>
    private static string Assets => Path.Combine(AppContext.BaseDirectory, "assets");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }
    }

    private World Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>An editor on the world, which makes what the hierarchy makes as a scene's entities are made, and says what it made last.</summary>
    private static (EditorViewModel Editor, Func<ulong> Made) Editor(World world)
    {
        var editor = new EditorViewModel(new Immediately(world));
        ulong made = 0;
        editor.Maker = (into, document) => made = SceneFile.Apply(into, document).Entities[0];
        Shown(editor);
        return (editor, () => made);
    }

    private static void Shown(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    private static InspectorSection Section(EditorViewModel editor, string title) =>
        Assert.Single(editor.Inspector.Sections, section => section.Title == title);

    /// <summary>
    /// The 2D Object menu makes a Sprite drawing nothing and one of each of the engine's shapes,
    /// drawing its white image; the Camera menu a 3D camera, a 2D one and a Camera Bounds 2D; undone,
    /// each is gone.
    /// </summary>
    [Fact]
    public void TheMenusMakeSpritesOfTheEnginesShapesAndCameras()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);

        Assert.Equal(["Sprite", "Square", "Circle", "Capsule", "Triangle", "Hexagon", "Tilemap"], NewEntity.Sprites.Select(sprite => sprite.Name));
        Assert.Equal(["Camera", "Camera 2D", "Camera Bounds 2D", "First Person Shot", "Third Person Shot"], NewEntity.Cameras.Select(camera => camera.Name));

        foreach (NewEntity shape in NewEntity.Sprites.Skip(1).Where(each => each.Component == SpriteEditor.Component))
        {
            Assert.True(editor.Hierarchy.Edits.Create(shape, null));
            Assert.Equal(world.ImageByName(shape.Name), world.SpriteImage(made()));
        }

        // A world that draws nothing has no camera to want, and says no sprite goes undrawn.
        Assert.Equal(0, world.UnseenSprites());

        // A capsule is twice as high as it is wide.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[3], null));
        Assert.Equal(new Vector2(1, 2), world.SpriteSize(made()));

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprite, null));
        ulong empty = made();
        Shown(editor);
        Assert.Equal(empty, editor.Hierarchy.Edits.Renaming?.Id);
        editor.Hierarchy.Edits.EndRename(true);
        Assert.Equal(default(ImageId), world.SpriteImage(empty));
        editor.History.Undo.Execute();
        Assert.Null(world.SpriteImage(empty));

        ComponentId twoD = world.ComponentByName("Camera2d")!.Value;
        ComponentId threeD = world.ComponentByName("Camera3d")!.Value;
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera2D, null));
        Assert.Contains(twoD, world.ComponentsOf(made()));
        string projection = world.ChoicesIn(made(), world.ComponentByName("Projection")!.Value)[string.Empty];
        Assert.Contains("\"FixedVertical\":{\"viewport_height\":10.0}", projection, StringComparison.Ordinal);
        Assert.Contains("\"near\":-1000.0", projection, StringComparison.Ordinal);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera, null));
        Assert.Contains(threeD, world.ComponentsOf(made()));
        Assert.DoesNotContain(twoD, world.ComponentsOf(made()));

        // A 2D camera is shown in the camera's section, which says it is one.
        editor.Select(made());
        Shown(editor);
        Assert.Null(Section(editor, "Camera").Detail);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera2D, null));
        editor.Select(made());
        Shown(editor);
        Assert.Equal("2D", Section(editor, "Camera").Detail);

        // A Camera Bounds 2D, the box a following camera keeps to.
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.CameraBounds2D, null));
        Assert.Contains(world.ComponentByName("CameraBounds2D")!.Value, world.ComponentsOf(made()));
    }

    /// <summary>
    /// The Camera menu's First Person Shot and Third Person Shot are each a shot following no one yet, turned by the
    /// game's Look action, and give the scene's 3D camera a director to show it, not its 2D one; one undo takes both
    /// away.
    /// </summary>
    [Theory]
    [InlineData("First Person Shot", "FirstPerson")]
    [InlineData("Third Person Shot", "ThirdPerson")]
    public void AShotIsShownByTheScenesCamera(string item, string following)
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera, null));
        ulong camera = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera2D, null));
        ulong flat = made();
        Shown(editor);

        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Cameras.Single(camera => camera.Name == item), null));
        ulong shot = made();
        Shown(editor);
        IReadOnlyList<ComponentId> carried = world.ComponentsOf(shot);
        foreach (string component in new[] { "CameraShot", following, "LookControl" })
        {
            Assert.Contains(world.ComponentByName(component)!.Value, carried);
        }

        ComponentId looking = world.ComponentByName("LookControl")!.Value;
        ComponentLayout layout = world.LayoutOf(looking)!;
        var bytes = new byte[layout.Size];
        world.ReadComponent(shot, looking, bytes);
        ulong look = editor.Input.Actions.Find("Player/Look")!.Id;
        Assert.Equal(look, BitConverter.ToUInt64(bytes, layout["look_action"].Offset));

        ComponentId director = world.ComponentByName(NewEntity.CameraDirector)!.Value;
        Assert.Contains(director, world.ComponentsOf(camera));
        Assert.DoesNotContain(director, world.ComponentsOf(flat));

        editor.History.Undo.Execute();
        Shown(editor);
        Assert.DoesNotContain(director, world.ComponentsOf(camera));
        Assert.Null(editor.Hierarchy.RowOf(shot));
    }

    /// <summary>
    /// A sprite's Material: none as it is made; a material file set in its row draws it, said by the
    /// row, and undone; one given as a material file is dropped on it draws it too, and undone leaves
    /// it none; one running Bevy's own surface is not given.
    /// </summary>
    [Fact]
    public void ASpritesMaterialIsGivenAndUndone()
    {
        string root = Path.Combine(Path.GetTempPath(), $"abyss-sprite-material-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(root, "assets", "fx"));
        Directory.CreateDirectory(Path.Combine(root, "shaders"));
        File.WriteAllText(Path.Combine(root, "shaders", "flash.wesl"), ShaderTemplates.Sprite);
        File.WriteAllText(Path.Combine(root, "assets", "fx", "flash.mat"), """{"abyssMaterial": 1, "shader": "shaders/flash.wesl"}""");
        File.WriteAllText(Path.Combine(root, "assets", "fx", "plain.mat"), """{"abyssMaterial": 1, "shader": "standard"}""");
        try
        {
            World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(root, "assets")) });
            _worlds.Add(world);
            (EditorViewModel editor, Func<ulong> made) = Editor(world);
            string assets = Path.Combine(root, "assets");
            editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts", "shaders"]);
            Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
            ulong sprite = made();
            editor.Select(sprite);
            Shown(editor);

            SpriteMaterialRow row = Assert.Single(Section(editor, "Sprite").Rows!.OfType<SpriteMaterialRow>());
            Assert.Equal(string.Empty, row.Key);
            Assert.Null(world.MaterialOf(sprite));

            row.Set("fx/flash.mat");
            Assert.Equal("fx/flash.mat", world.PathOf(world.MaterialOf(sprite)!.Value));
            Shown(editor);
            Assert.Equal("fx/flash.mat", row.Key);
            editor.History.Undo.Execute();
            Assert.Null(world.MaterialOf(sprite));

            editor.Assign([sprite], "fx/flash.mat");
            Assert.Equal("fx/flash.mat", world.PathOf(world.MaterialOf(sprite)!.Value));
            editor.History.Undo.Execute();
            Assert.Null(world.MaterialOf(sprite));

            int changes = editor.History.Count;
            editor.Assign([sprite], "fx/plain.mat");
            Assert.Null(world.MaterialOf(sprite));
            Assert.Equal(changes, editor.History.Count);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A test that cannot tidy up is not a test that failed.
            }
        }
    }

    /// <summary>
    /// A sprite's section: the image it draws, by its shape's name or its file's path, changed to
    /// another and to none, and undone; its Draw Mode by a sprite's draw modes' names; its Flip; its
    /// Size, its image's own until one is given, and its image's again; and its Pivot, picked at a
    /// place as one change.
    /// </summary>
    [Fact]
    public void ASpritesSectionShowsAndChangesWhatItDraws()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        ulong sprite = made();
        editor.Select(sprite);
        Shown(editor);

        InspectorSection section = Section(editor, "Sprite");
        Assert.Equal(
            [typeof(SpriteImageRow), typeof(SpriteMaterialRow), typeof(ChoiceRow), typeof(TicksRow), typeof(ChoiceRow), typeof(SpriteSizeRow), typeof(PivotRow), typeof(FieldRow), typeof(FieldRow)],
            section.Rows!.Select(row => row.GetType()));
        Assert.Equal(["Image", "Material", "Color", "Flip", "Draw Mode", "Size", "Pivot", "Sorting Layer", "Order in Layer"], section.Rows!.Select(row => row.Label));
        Assert.DoesNotContain(editor.Inspector.Sections, other => other.Title is "Anchor" or "Sorting Order");

        var image = (SpriteImageRow)section.Rows![0];
        Assert.Equal("Square", image.Key);

        image.Set("Circle");
        Assert.Equal(world.ImageByName("Circle"), world.SpriteImage(sprite));
        Shown(editor);
        Assert.Equal("Circle", image.Key);

        image.Set("textures/checker.png");
        Assert.Equal("textures/checker.png", world.PathOf(world.SpriteImage(sprite)!.Value));
        Shown(editor);
        Assert.Equal("textures/checker.png", image.Key);

        image.Set(string.Empty);
        Assert.Equal(default(ImageId), world.SpriteImage(sprite));
        editor.History.Undo.Execute();
        Assert.Equal("textures/checker.png", world.PathOf(world.SpriteImage(sprite)!.Value));
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.Equal(world.ImageByName("Square"), world.SpriteImage(sprite));

        var mode = (ChoiceRow)section.Rows![4];
        Assert.Equal(["Simple", "Scaled", "Sliced", "Tiled"], mode.Choice.Variants.Select(variant => mode.NameOf(variant.Name)));
        Assert.True(mode.Choice.Choose("Sliced"));
        Shown(editor);
        Assert.Equal("Sliced", mode.Choice.Variant);

        var flip = (TicksRow)section.Rows![3];
        Assert.Equal(["X", "Y"], flip.Ticks.Select(tick => tick.Label));
        flip.Ticks[0].Field.Values[0].Flag = true;
        Shown(editor);
        Assert.True(flip.Ticks[0].Field.Values[0].Flag);
        Assert.False(flip.Ticks[1].Field.Values[0].Flag);

        var size = (SpriteSizeRow)section.Rows![5];
        Assert.Equal((false, 1d, 1d), (size.Custom, size.Width, size.Height));
        size.Set(0, -5);
        size.Set(1, double.NaN);
        Assert.False(size.Custom, "nothing below zero, nor what is not a number");
        size.Set(0, 3);
        Shown(editor);
        Assert.Equal((true, 3d, 1d), (size.Custom, size.Width, size.Height));
        Assert.Equal(new System.Numerics.Vector2(1, 1), world.SpriteSize(sprite));
        size.UseImageSize();
        Shown(editor);
        Assert.Equal((false, 1d), (size.Custom, size.Width));

        var pivot = (PivotRow)section.Rows![6];
        Assert.Equal("Center", pivot.Place);
        int before = editor.History.Count;
        pivot.Use("Top Left");
        Shown(editor);
        Assert.Equal("Top Left", pivot.Place);
        Assert.Equal([-0.5, 0.5], pivot.Numbers.Values.Select(value => value.Value));
        Assert.Equal(before + 1, editor.History.Count);
        pivot.Numbers.Values[0].Value = 0.25;
        Shown(editor);
        Assert.Equal(PivotRow.Custom, pivot.Place);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Shown(editor);
        Assert.Equal("Center", pivot.Place);
    }

    /// <summary>
    /// Several sprites picked share their section: what differs among them is said, and an image or a
    /// place given is given to each of them as one change.
    /// </summary>
    [Fact]
    public void SeveralSpritesPickedAreChangedTogether()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
        ulong square = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[2], null));
        ulong circle = made();

        Shown(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == square));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == circle), toggle: true);
        Shown(editor);
        var image = (SpriteImageRow)Section(editor, "Sprite").Rows![0];
        Assert.True(image.Mixed);

        int before = editor.History.Count;
        image.Set("Hexagon");
        Assert.Equal(before + 1, editor.History.Count);
        Assert.Equal(world.ImageByName("Hexagon"), world.SpriteImage(square));
        Assert.Equal(world.ImageByName("Hexagon"), world.SpriteImage(circle));
        Shown(editor);
        Assert.False(image.Mixed);
    }

    /// <summary>
    /// A sprite's section ends with its Sorting Layer, a list of the game's layers, and its Order in
    /// Layer: every sprite starts on Default at zero, a layer picked and an order typed are kept on
    /// it, each one change undone, and several sprites picked are given a layer together.
    /// </summary>
    [Fact]
    public void ASpritesSortingLayerAndOrderAreRowsOfItsSection()
    {
        string game = Path.Combine(Path.GetTempPath(), "abyss-sorting-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(game);
        try
        {
            World world = Project();
            (EditorViewModel editor, Func<ulong> made) = Editor(world);
            editor.Sorting.Open(game);
            SortingLayer front = editor.Sorting.Add()!;

            Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[1], null));
            ulong square = made();
            Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[2], null));
            ulong circle = made();
            editor.Select(square);
            Shown(editor);

            var layer = (FieldRow)Section(editor, "Sprite").Rows![7];
            var order = (FieldRow)Section(editor, "Sprite").Rows![8];
            Assert.True(layer.Field.IsSortingLayer);
            Assert.False(order.Field.IsSortingLayer);
            Assert.Equal(SortingLayers.Default, layer.Field.SortingLayer);
            Assert.Equal(0d, order.Field.Values[0].Value);

            int before = editor.History.Count;
            Assert.True(layer.Field.UseSortingLayer(front.Id));
            Assert.Equal(before + 1, editor.History.Count);
            order.Field.Values[0].Value = 3;
            Shown(editor);
            layer = (FieldRow)Section(editor, "Sprite").Rows![7];
            order = (FieldRow)Section(editor, "Sprite").Rows![8];
            Assert.Equal(front.Id, layer.Field.SortingLayer);
            Assert.Equal(3d, order.Field.Values[0].Value);

            editor.History.Undo.Execute();
            editor.History.Undo.Execute();
            Shown(editor);
            layer = (FieldRow)Section(editor, "Sprite").Rows![7];
            Assert.Equal(SortingLayers.Default, layer.Field.SortingLayer);

            // Two picked, on different layers: neither said, and one given to both as one change.
            Assert.True(layer.Field.UseSortingLayer(front.Id));
            Shown(editor);
            editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == square));
            editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == circle), toggle: true);
            Shown(editor);
            layer = (FieldRow)Section(editor, "Sprite").Rows![7];
            Assert.Null(layer.Field.SortingLayer);
            before = editor.History.Count;
            Assert.True(layer.Field.UseSortingLayer(SortingLayers.Default));
            Assert.Equal(before + 1, editor.History.Count);
            Shown(editor);
            layer = (FieldRow)Section(editor, "Sprite").Rows![7];
            Assert.Equal(SortingLayers.Default, layer.Field.SortingLayer);

            Assert.False(order.Field.UseSortingLayer(front.Id), "not a layer's row");
        }
        finally
        {
            Directory.Delete(game, recursive: true);
        }
    }

    /// <summary>
    /// A sprite is kept in a scene by what it draws - a shape by its name, a file by its path - with
    /// what else it holds, written and read back as the file would be, and built again drawing it.
    /// </summary>
    [Fact]
    public void ASpriteIsKeptInASceneByWhatItDraws()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Sprites[2], null));
        ulong circle = made();
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing("textures/checker.png"), null));
        ulong checker = made();
        Shown(editor);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == circle));
        Shown(editor);
        var flip = (TicksRow)Section(editor, "Sprite").Rows![3];
        flip.Ticks[1].Field.Values[0].Flag = true;
        Assert.True(((FieldRow)Section(editor, "Sprite").Rows![7]).Field.UseSortingLayer(7));
        ((FieldRow)Section(editor, "Sprite").Rows![8]).Field.Values[0].Value = -4;

        SceneDocument document = SceneFile.Capture(world, [circle, checker]).Document;

        // Its sorting layer and order where they are not Default and zero, which a load gives.
        SceneComponent sorting = Assert.Single(document.Entities[0].Components, component => component.Name == SpriteEditor.SortingComponent);
        Assert.Equal(["layer", "order"], sorting.Fields.Select(field => field.Name));
        Assert.DoesNotContain(document.Entities[1].Components, component => component.Name == SpriteEditor.SortingComponent);
        SceneField Image(int at) => Assert.Single(
            Assert.Single(document.Entities[at].Components, component => component.Name == "Sprite").Fields,
            field => field.Name == SpriteImageRow.Path);
        Assert.Equal("""{"shape":"Circle"}""", Image(0).Choice);
        Assert.Equal("textures/checker.png", SpriteImageRow.KeyOf(Image(1).Choice!));

        using var file = new MemoryStream();
        SceneJson.Write(document, file);
        file.Position = 0;
        SceneDocument read = SceneJson.Read(file);

        World other = Project();
        SceneLoad loaded = SceneFile.Apply(other, read);
        Assert.Equal(other.ImageByName("Circle"), other.SpriteImage(loaded.Entities[0]));
        Assert.Equal("textures/checker.png", other.PathOf(other.SpriteImage(loaded.Entities[1])!.Value));
        Assert.Equal(document.Entities[0].Components.Select(component => component.Name), SceneFile.Capture(other, [loaded.Entities[0]]).Document.Entities[0].Components.Select(component => component.Name));
        Assert.Contains("flip_y", SceneFile.Capture(other, [loaded.Entities[0]]).Document.Entities[0].Components.Single(component => component.Name == "Sprite").Fields.Select(field => field.Name));
        SceneComponent again = SceneFile.Capture(other, [loaded.Entities[0]]).Document.Entities[0].Components.Single(component => component.Name == SpriteEditor.SortingComponent);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(sorting.Fields), System.Text.Json.JsonSerializer.Serialize(again.Fields));
    }

    /// <summary>
    /// A Sorting Group is added from Add Component under its own name, and shows its Sorting Layer, a
    /// list of the game's layers, its Order in Layer and Sort At Root; each edit is one change undone,
    /// and a scene keeps it, written and read back.
    /// </summary>
    [Fact]
    public void ASortingGroupIsAddedEditedAndKeptInAScene()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Empty, null));
        ulong knight = made();
        editor.Select(knight);
        Shown(editor);

        editor.Inspector.AddComponent.Open();
        Shown(editor);
        AddableEntry entry = Assert.Single(editor.Inspector.AddComponent.Results, each => each.Component == SortingGroupEditor.Component);
        Assert.Equal("Sorting Group", entry.Title);
        editor.Inspector.AddComponent.Add(entry);
        Shown(editor);

        FieldRow Row(int at) => (FieldRow)Section(editor, "Sorting Group").Rows![at];
        Assert.Equal(["Sorting Layer", "Order in Layer", "Sort At Root"], Section(editor, "Sorting Group").Rows!.Select(row => row.Label));
        Assert.True(Row(0).Field.IsSortingLayer);
        Assert.True(Row(2).Field.IsFlag);
        Assert.Equal((SortingLayers.Default, 0d, false), (Row(0).Field.SortingLayer, Row(1).Field.Values[0].Value, Row(2).Field.Values[0].Flag));

        int before = editor.History.Count;
        Assert.True(Row(0).Field.UseSortingLayer(7));
        Row(1).Field.Values[0].Value = 2;
        Row(2).Field.Values[0].Flag = true;
        Shown(editor);
        Assert.Equal(before + 3, editor.History.Count);
        Assert.Equal((7u, 2d, true), (Row(0).Field.SortingLayer!.Value, Row(1).Field.Values[0].Value, Row(2).Field.Values[0].Flag));

        SceneDocument document = SceneFile.Capture(world, [knight]).Document;
        SceneComponent group = Assert.Single(document.Entities[0].Components, component => component.Name == SortingGroupEditor.Component);
        Assert.Equal(["layer", "order", "sort_at_root"], group.Fields.Select(field => field.Name));
        using var file = new MemoryStream();
        SceneJson.Write(document, file);
        file.Position = 0;
        World other = Project();
        SceneLoad loaded = SceneFile.Apply(other, SceneJson.Read(file));
        SceneComponent again = SceneFile.Capture(other, [loaded.Entities[0]]).Document.Entities[0].Components.Single(component => component.Name == SortingGroupEditor.Component);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(group.Fields), System.Text.Json.JsonSerializer.Serialize(again.Fields));

        editor.History.Undo.Execute();
        Shown(editor);
        Assert.False(Row(2).Field.Values[0].Flag);
    }

    /// <summary>
    /// An image let go of over the Scene panel makes a sprite drawing it, named after it: under the
    /// pointer on the XY plane in the 2D view, where the camera turns about in the 3D one; let go of
    /// on a row of the hierarchy, under that row's entity. Picked as it arrives, and not given a name
    /// to type, as what a menu makes is.
    /// </summary>
    [Fact]
    public void AnImageLetGoOfMakesASpriteWhereItWasLetGoOf()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        var view = new Vector2(800, 600);
        FlyCamera camera = editor.Scene.Camera;

        Assert.Equal(camera.TargetPivot, editor.DroppedAt(new Vector2(100, 100), view));

        camera.SetTwoD(true, instant: true);
        camera.LookAt(new Vector3(10, 20, 30), Quaternion.Identity, 300, instant: true, orthographic: true);
        Vector3 middle = editor.DroppedAt(view / 2, view);
        Assert.Equal(new Vector3(10, 20, 0), middle);
        Vector3 right = editor.DroppedAt(new Vector2(700, 300), view);
        Assert.True(right.X > 10 && right.Z == 0, $"to the right: {right}");

        // Still turning to look along -Z: where the pointer's line meets the plane, not where it starts.
        camera.LookAt(new Vector3(10, 20, 0), Quaternion.CreateFromYawPitchRoll(0.4f, 0f, 0f), 300, instant: true, orthographic: true);
        Vector3 turned = editor.DroppedAt(view / 2, view);
        Assert.True(Vector3.Distance(turned, new Vector3(10, 20, 0)) < 1e-3f, $"on what the middle of the view looks at: {turned}");
        camera.LookAt(new Vector3(10, 20, 30), Quaternion.Identity, 300, instant: true, orthographic: true);

        editor.SceneActions.DrawInScene(view / 2, view, "textures/checker.png");
        ulong dropped = made();
        Shown(editor);
        Assert.Equal(dropped, editor.Hierarchy.SelectedId);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        Assert.Equal("textures/checker.png", world.PathOf(world.SpriteImage(dropped)!.Value));
        Assert.Equal("checker", world.EntityName(dropped));
        Assert.Equal(new Vector3(10, 20, 0), Translation(world.ReadTransform(dropped)!.Value));

        Shown(editor);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Drawing("textures/checker.png"), editor.Hierarchy.Entities.Single(row => row.Id == dropped)));
        Assert.Equal(dropped, world.ParentOf(made()));

        SceneEntity written = NewEntity.Drawing("sprites/hero.png", new Vector3(1, 2, 0)).Written("hero", atTop: true);
        Assert.Equal(["translation.x", "translation.y", "translation.z"], written.Components[0].Fields.Select(field => field.Name));
        Assert.Equal("""{"image":"sprites/hero.png"}""", written.Components[1].Fields.Single().Choice);
    }

    private static Vector3 Translation(Transform transform) => new(transform.TranslationX, transform.TranslationY, transform.TranslationZ);

    /// <summary>
    /// The New Scene window offers a 2D template, a Main Camera that is a 2D camera and no light; a
    /// scene made from it opens in the Scene panel's 2D view.
    /// </summary>
    [Fact]
    public void TheTwoDTemplateIsASpriteSceneOpenedInTheTwoDView()
    {
        Assert.Equal(["Basic", "2D", "Empty"], SceneTemplate.All.Select(template => template.Name));
        Assert.True(SceneTemplate.TwoDimensional.TwoD);
        SceneEntity camera = Assert.Single(SceneTemplate.TwoDimensional.Document().Entities);
        Assert.Equal(["Transform", "Camera2d", "Projection", "AudioListener"], camera.Components.Select(component => component.Name));
        Assert.Contains("\"FixedVertical\":{\"viewport_height\":10.0}", camera.Components[2].Fields[0].Choice, StringComparison.Ordinal);

        World world = Project();
        (EditorViewModel editor, _) = Editor(world);
        SceneTemplate? asked = null;
        editor.Questions.MakeScene = template => asked = template;
        Assert.True(editor.Questions.AskNewScene());
        editor.Questions.NewSceneChoice!.Picked = SceneTemplate.TwoDimensional;
        editor.Questions.NewSceneChoice.Create();
        Assert.Same(SceneTemplate.TwoDimensional, asked);
        Assert.True(editor.Scene.Camera.TwoD);
        Assert.Equal(EditorQuestions.SpriteSceneSize, editor.Scene.Camera.TargetSize);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
