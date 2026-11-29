using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A camera's sky in the editor: Sky and Skybox offered by Add Component to a 3D camera alone, one of
/// them at a time, the other grayed with why; and a Skybox's section - its cubemap, how bright,
/// turned how far - changed, kept in a scene and undone.
/// </summary>
public sealed class SkyboxEditingTests : IDisposable
{
    private const ulong Entity = 1;

    private static readonly AddableComponent[] Catalog =
    [
        new(SkyEditor.Component, "abyss_core"),
        new(SkyboxEditor.Component, "abyss_core"),
        new("Transform", "bevy_transform"),
    ];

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

    /// <summary>
    /// A sky is offered to a 3D camera alone, grayed on anything else with why; a camera drawing a
    /// Sky is offered no Skybox, and one drawing a Skybox no Sky, each saying so; and a grayed line
    /// adds nothing, where any other adds what it says.
    /// </summary>
    [Fact]
    public void ASkyIsOfferedToA3DCameraAloneAndOneAtATime()
    {
        InspectorViewModel plain = Carrying();
        Assert.Equal("Only a 3D camera draws a sky", WhyNot(plain, SkyEditor.Component));
        Assert.Equal("Only a 3D camera draws a sky", WhyNot(plain, SkyboxEditor.Component));
        Assert.Null(WhyNot(plain, "Transform"));
        Assert.Equal("Only a 3D camera draws a sky", WhyNot(Carrying("Camera", "Camera2d"), SkyboxEditor.Component));

        InspectorViewModel camera = Carrying("Camera", "Camera3d");
        Assert.Null(WhyNot(camera, SkyEditor.Component));
        Assert.Null(WhyNot(camera, SkyboxEditor.Component));
        Assert.Equal(
            [("Sky", SkyEditor.Component), ("Skybox", SkyboxEditor.Component), ("Transform", "Transform")],
            camera.AddComponent.Results.Select(entry => (entry.Title, entry.Component)));

        InspectorViewModel gradient = Carrying("Camera", "Camera3d", SkyEditor.Component);
        Assert.DoesNotContain(gradient.AddComponent.Results, entry => entry.Component == SkyEditor.Component);
        Assert.Equal("It draws a Sky already: remove it first", WhyNot(gradient, SkyboxEditor.Component));
        Assert.Equal("It draws a Skybox already: remove it first", WhyNot(Carrying("Camera", "Camera3d", SkyboxEditor.Component), SkyEditor.Component));

        List<Change> changes = Changes.All(gradient);
        gradient.AddComponent.Add(Assert.Single(gradient.AddComponent.Results, entry => entry.Component == SkyboxEditor.Component));
        Assert.Empty(changes);
        gradient.AddComponent.Add(Assert.Single(gradient.AddComponent.Results, entry => entry.Component == "Transform"));
        Assert.Equal("Transform", Assert.IsType<AddComponentChange>(Assert.Single(changes)).Component);
    }

    /// <summary>
    /// A Skybox added to a camera is a section of its Image, a slot of cubemaps alone, its Brightness
    /// and Turn, a clear day's and none, and Lights the Scene, ticked, and its Light Intensity; given a
    /// file, the camera draws the cubemap that file is, not its flat image, as bright, as turned and
    /// lighting as typed; kept in a scene by its file and drawn from it in another world; and undone,
    /// it draws none again.
    /// </summary>
    [Fact]
    public void ASkyboxsSectionChangesItsCubemapAndIsKeptInAScene()
    {
        World world = Project();
        (EditorViewModel editor, Func<ulong> made) = Editor(world);
        Assert.True(editor.Hierarchy.Edits.Create(NewEntity.Camera, null));
        ulong camera = made();
        editor.Select(camera);
        Shown(editor);

        editor.Inspector.AddComponent.Open();
        Shown(editor);
        AddableEntry entry = Assert.Single(editor.Inspector.AddComponent.Results, each => each.Component == SkyboxEditor.Component);
        Assert.Equal(("Skybox", (string?)null), (entry.Title, entry.WhyNot));
        editor.Inspector.AddComponent.Add(entry);
        Shown(editor);
        int added = editor.History.Count;

        InspectorSection section = Section(editor, "Skybox");
        Assert.Equal([typeof(SpriteImageRow), typeof(FieldRow), typeof(FieldRow), typeof(FieldRow), typeof(FieldRow)], section.Rows!.Select(row => row.GetType()));
        Assert.Equal(["Image", "Brightness", "Turn", "Lights the Scene", "Light Intensity"], section.Rows!.Select(row => row.Label));
        var image = (SpriteImageRow)section.Rows![0];
        Assert.True(image.Cubemaps);
        Assert.False(image.OffersShapes);
        Assert.Equal(string.Empty, image.Key);
        FieldRow Number(int at) => (FieldRow)Section(editor, "Skybox").Rows![at];
        Assert.Equal((1000d, 0d, 900d), (Number(1).Field.Values[0].Value, Number(2).Field.Values[0].Value, Number(4).Field.Values[0].Value));
        Assert.True(Number(3).Field.IsFlag);
        Assert.True(Number(3).Field.Values[0].Flag, "the sky lights the scene to begin with");
        Assert.Equal(new CameraSkybox(default), world.SkyboxOf(camera));

        image.Set("textures/checker.png");
        Shown(editor);
        Assert.Equal("textures/checker.png", image.Key);
        ImageId cube = world.SkyboxOf(camera)!.Value.Image;
        Assert.Equal(world.LoadCubemap("textures/checker.png"), cube);
        Assert.NotEqual(world.LoadImage("textures/checker.png"), cube);

        Number(1).Field.Values[0].Value = 800;
        Number(2).Field.Values[0].Value = 45;
        Number(3).Field.Values[0].Flag = false;
        Number(4).Field.Values[0].Value = 600;
        Shown(editor);
        Assert.Equal(new CameraSkybox(cube, 800f, 45f, false, 600f), world.SkyboxOf(camera));

        SceneDocument document = SceneFile.Capture(world, [camera]).Document;
        SceneComponent kept = Assert.Single(document.Entities[0].Components, component => component.Name == SkyboxEditor.Component);
        Assert.Contains("\"textures/checker.png\"", Assert.IsType<string>(Assert.Single(kept.Fields, field => field.Name == SkyboxEditor.Image).Choice), StringComparison.Ordinal);
        using var file = new MemoryStream();
        SceneJson.Write(document, file);
        file.Position = 0;
        World other = Project();
        ulong again = SceneFile.Apply(other, SceneJson.Read(file)).Entities[0];
        Assert.Equal(new CameraSkybox(other.LoadCubemap("textures/checker.png"), 800f, 45f, false, 600f), other.SkyboxOf(again));

        editor.Inspector.AddComponent.Open();
        Shown(editor);
        Assert.Equal("It draws a Skybox already: remove it first", Assert.Single(editor.Inspector.AddComponent.Results, each => each.Component == SkyEditor.Component).WhyNot);

        while (editor.History.Count > added)
        {
            editor.History.Undo.Execute();
        }

        Shown(editor);
        Assert.Equal(string.Empty, ((SpriteImageRow)Section(editor, "Skybox").Rows![0]).Key);
        Assert.Equal(new CameraSkybox(default), world.SkyboxOf(camera));
    }

    private static InspectorViewModel Carrying(params string[] components)
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [.. components.Select((name, at) => Snapshots.Undescribed((uint)(3 + at), name, 8))]) with
        {
            Addable = Catalog,
        });
        return inspector;
    }

    private static string? WhyNot(InspectorViewModel inspector, string component) =>
        Assert.Single(inspector.AddComponent.Results, entry => entry.Component == component).WhyNot;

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

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
