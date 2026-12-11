using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A material's picture in its inspector: one of the engine's shapes drawn with it, apart from every
/// scene and the engine's; its shape the person's, kept in their preferences; built again for another
/// shape, let go of when the inspector shows something else; sharing the engine's preview with a
/// model's, neither taking the other's off it; and its light switched.
/// </summary>
public sealed class MaterialPreviewTests : IDisposable
{
    private const string Red = "materials/red.mat";
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-material-preview-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public MaterialPreviewTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "materials"));
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllText(Path.Combine(Assets, Red), MaterialFiles.New);
        File.Copy(Sample("door.gltf"), Path.Combine(Assets, DoorModel));
    }

    private string Assets => Path.Combine(_game, "assets");

    private string PreferencesFile => Path.Combine(_game, "editor.json");

    public void Dispose()
    {
        foreach (World world in _worlds)
        {
            world.Dispose();
        }

        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>A model of the sample's, by its path under its models folder.</summary>
    private static string Sample(string model)
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "dotnet", "Abyss.slnx")))
            {
                return Path.Combine(folder.FullName, "dotnet", "samples", "Abyss.Orbit", "assets", "models", model);
            }
        }

        throw new InvalidOperationException($"no repository above {AppContext.BaseDirectory}");
    }

    private (World World, EditorViewModel Editor) Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world)) { Preferences = new EditorPreferences(PreferencesFile) };
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return (world, editor);
    }

    /// <summary>The inspector of the file at <paramref name="path"/>, picked in the Project panel and read.</summary>
    private static T Inspector<T>(EditorViewModel editor, string path)
        where T : InspectedFileViewModel
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        editor.RequestCapture();
        editor.Show();
        return Assert.IsType<T>(project.Inspected);
    }

    /// <summary>The engine's row for an entity, or null for one that is not there.</summary>
    private static EntityRow? Row(World world, ulong entity)
    {
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int written = world.Entities(0, rows, out _);
        return rows.Take(written).Where(row => row.Id == entity).Cast<EntityRow?>().FirstOrDefault();
    }

    /// <summary>
    /// A material followed is a sphere in no scene, the engine's, the preview's; followed again,
    /// the same one. Another shape picked is the person's, written to their preferences and read
    /// back, and the material is built again on it, the sphere let go of; nothing followed lets go of
    /// it and of the preview.
    /// </summary>
    [Fact]
    public void AMaterialsPreviewIsTheShapePickedDrawnWithIt()
    {
        (World world, EditorViewModel editor) = Project();
        MaterialFileViewModel file = Inspector<MaterialFileViewModel>(editor, Red);
        Assert.NotNull(file.Material);
        MaterialPreview preview = editor.MaterialPreview;
        Assert.Equal(PreviewShape.Sphere, preview.Shape);

        preview.Follow(file);
        Assert.Equal(Red, preview.Shown);
        ulong sphere = preview.Instance;
        EntityRow shown = Assert.NotNull(Row(world, sphere));
        Assert.Equal(SceneId.None, shown.Scene);
        Assert.True(shown.Flags.HasFlag(EntityKind.Engine), "the engine's");
        Assert.Same(preview, preview.Stage.Holder);
        preview.Follow(file);
        Assert.Equal(sphere, preview.Instance);

        preview.SetShape(PreviewShape.Cube);
        Assert.Equal(PreviewShape.Cube, preview.Shape);
        Assert.Contains("\"previewShape\": \"cube\"", File.ReadAllText(PreferencesFile), StringComparison.Ordinal);
        Assert.Equal(PreviewShape.Cube, new EditorPreferences(PreferencesFile).PreviewShape);
        preview.Follow(file);
        Assert.NotEqual(sphere, preview.Instance);
        Assert.NotEqual(0UL, preview.Instance);
        Assert.Null(Row(world, sphere));

        ulong cube = preview.Instance;
        preview.Follow(null);
        Assert.Null(preview.Shown);
        Assert.Equal(0UL, preview.Instance);
        Assert.Null(Row(world, cube));
        Assert.Null(preview.Stage.Holder);
    }

    /// <summary>
    /// A material running a sprite's shader is shown on a square sprite drawn with it, whatever the
    /// shape, and says so; one of Bevy's own surface after it is shown on its shape again.
    /// </summary>
    [Fact]
    public void ASpritesMaterialIsShownOnASprite()
    {
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Path.Combine(_game, "shaders", "flash.wesl"), ShaderTemplates.Sprite);
        File.WriteAllText(Path.Combine(Assets, "materials", "flash.mat"), """{"abyssMaterial": 1, "shader": "shaders/flash.wesl"}""");
        (World world, EditorViewModel editor) = Project();
        MaterialPreview preview = editor.MaterialPreview;

        preview.Follow(Inspector<MaterialFileViewModel>(editor, "materials/flash.mat"));
        Assert.True(preview.ShowsFlat);
        ulong sprite = preview.Instance;
        Assert.NotEqual(0UL, sprite);
        Assert.Contains(SpriteEditor.Component, world.ComponentsOf(sprite).Select(world.NameOf));
        Assert.Equal("materials/flash.mat", world.PathOf(Assert.NotNull(world.MaterialOf(sprite))));
        Assert.Equal(world.ImageByName("Square"), world.SpriteImage(sprite));

        preview.Follow(Inspector<MaterialFileViewModel>(editor, Red));
        Assert.False(preview.ShowsFlat);
        Assert.DoesNotContain(SpriteEditor.Component, world.ComponentsOf(preview.Instance).Select(world.NameOf));
    }

    /// <summary>
    /// A material running a UI shader is shown on a UI element drawn with it, whatever the shape, and
    /// says it is shown flat; one of Bevy's own surface after it is shown on its shape again.
    /// </summary>
    [Fact]
    public void AUiMaterialIsShownOnAUiElement()
    {
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Path.Combine(_game, "shaders", "glow.wesl"), ShaderTemplates.Ui);
        File.WriteAllText(Path.Combine(Assets, "materials", "glow.mat"), """{"abyssMaterial": 1, "shader": "shaders/glow.wesl"}""");
        (World world, EditorViewModel editor) = Project();
        MaterialPreview preview = editor.MaterialPreview;

        preview.Follow(Inspector<MaterialFileViewModel>(editor, "materials/glow.mat"));
        Assert.True(preview.ShowsFlat);
        ulong element = preview.Instance;
        Assert.NotEqual(0UL, element);
        string[] components = [.. world.ComponentsOf(element).Select(world.NameOf)];
        Assert.Contains("Node", components);
        Assert.Contains(UiMaterialEditor.Component, components);
        Assert.Equal("materials/glow.mat", world.PathOf(Assert.NotNull(world.MaterialOf(element))));

        preview.Follow(Inspector<MaterialFileViewModel>(editor, Red));
        Assert.False(preview.ShowsFlat);
        Assert.DoesNotContain("Node", world.ComponentsOf(preview.Instance).Select(world.NameOf));
    }

    /// <summary>
    /// A material running a text shader is shown on letters it draws: a UI element with a text.
    /// </summary>
    [Fact]
    public void ATextMaterialIsShownOnLetters()
    {
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Path.Combine(_game, "shaders", "gold.wesl"), ShaderTemplates.Text);
        File.WriteAllText(Path.Combine(Assets, "materials", "gold.mat"), """{"abyssMaterial": 1, "shader": "shaders/gold.wesl"}""");
        (World world, EditorViewModel editor) = Project();
        MaterialPreview preview = editor.MaterialPreview;

        preview.Follow(Inspector<MaterialFileViewModel>(editor, "materials/gold.mat"));
        Assert.True(preview.ShowsFlat);
        string[] components = [.. world.ComponentsOf(preview.Instance).Select(world.NameOf)];
        Assert.Contains("Text", components);
        Assert.Contains(UiMaterialEditor.Component, components);
        Assert.Equal("materials/gold.mat", world.PathOf(Assert.NotNull(world.MaterialOf(preview.Instance))));
    }

    /// <summary>
    /// A model and a material share the engine's preview: one picked while the other is shown takes
    /// it, and the other let go of afterwards, later in the same frame, leaves it showing the one
    /// picked. Its light, switched off, is off for both, and on again.
    /// </summary>
    [Fact]
    public void AModelAndAMaterialShareThePreviewAndItsLight()
    {
        (World world, EditorViewModel editor) = Project();
        editor.Models.Finish();
        editor.Show();
        ImportViewModel door = Inspector<ImportViewModel>(editor, DoorModel);
        door.Poll();
        editor.Preview.Follow(door);
        Assert.Same(editor.Preview, editor.Preview.Stage.Holder);

        MaterialFileViewModel red = Inspector<MaterialFileViewModel>(editor, Red);
        editor.MaterialPreview.Follow(red);
        editor.Preview.Follow(null);
        Assert.Same(editor.MaterialPreview, editor.MaterialPreview.Stage.Holder);
        Assert.NotNull(Row(world, editor.MaterialPreview.Instance));

        door = Inspector<ImportViewModel>(editor, DoorModel);
        door.Poll();
        editor.Preview.Follow(door);
        editor.MaterialPreview.Follow(null);
        Assert.Same(editor.Preview, editor.Preview.Stage.Holder);
        Assert.NotEqual(0UL, editor.Preview.Instance);

        Assert.Same(editor.Preview.Stage, editor.MaterialPreview.Stage);
        Assert.True(editor.Preview.Stage.Lit);
        editor.MaterialPreview.Stage.SwitchLight();
        Assert.False(editor.Preview.Stage.Lit);
        editor.Preview.Stage.SwitchLight();
        Assert.True(editor.MaterialPreview.Stage.Lit);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
