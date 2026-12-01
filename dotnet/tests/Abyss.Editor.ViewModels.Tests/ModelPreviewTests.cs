using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A model's picture in its inspector: an instance of its prefab apart from every scene - the
/// engine's, so the hierarchy does not list it - held where its picked clip's playhead is, built
/// again as it was bound when no clip is picked, let go of when the inspector shows something else,
/// and turned and moved in within its limits.
/// </summary>
/// <remarks>The model is the sample's door, which the repository makes.</remarks>
public sealed class ModelPreviewTests : IDisposable
{
    private const string DoorModel = "models/door.gltf";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-model-preview-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ModelPreviewTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "models"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Sample("door.gltf"), Path.Combine(Assets, "models", "door.gltf"));
    }

    private string Assets => Path.Combine(_game, "assets");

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
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return (world, editor);
    }

    private static ImportViewModel Inspector(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/" + path[..path.LastIndexOf('/')])!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<ImportViewModel>(project.Inspected);
    }

    private static void Frames(World world, int count)
    {
        for (int i = 0; i < count; i++)
        {
            world.RunBevyFrame();
            world.Tick();
        }
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            Frames(world, 1);
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>The clip an animator holds and how far into it, or null for none.</summary>
    /// <remarks>
    /// Its pose is the engine's to draw, which its own tests check; the move handles' placements,
    /// which other tests read a transform by, leave the engine's entities out, the preview's too.
    /// </remarks>
    private static (string Path, float Time)? Held(World world, ulong animator) =>
        world.AnimatorOf(animator).Clips is [var main, ..] ? (world.PathOf(main.Clip), main.Time) : null;

    /// <summary>The engine's row for an entity, or null for one that is not there.</summary>
    private static EntityRow? Row(World world, ulong entity)
    {
        world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int written = world.Entities(0, rows, out _);
        return rows.Take(written).Where(row => row.Id == entity).Cast<EntityRow?>().FirstOrDefault();
    }

    /// <summary>
    /// The door followed: its instance built in no scene, the engine's, and not in the hierarchy;
    /// Open picked and its playhead at 0.4 s holds it there as frames go by, then at its end; Open
    /// unpicked builds the door again as it was bound, holding nothing; and nothing followed lets go
    /// of it.
    /// </summary>
    [Fact]
    public void AModelsPreviewIsAnInstanceApartHeldWhereItsPlayheadIs()
    {
        (World world, EditorViewModel editor) = Project();
        editor.Models.Finish();
        editor.Show();
        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();

        editor.Preview.Follow(import);
        Assert.Equal(DoorModel, editor.Preview.Shown);
        Assert.Equal(string.Empty, editor.Preview.Status);
        ulong root = editor.Preview.Instance;
        Assert.NotEqual(0UL, root);
        EntityRow shown = Assert.NotNull(Row(world, root));
        Assert.Equal(SceneId.None, shown.Scene);
        Assert.True(shown.Flags.HasFlag(EntityKind.Engine), "the engine's");

        editor.RequestCapture();
        editor.Show();
        Assert.DoesNotContain(editor.Hierarchy.Entities, row => editor.Preview.Parts.Values.Contains(row.Id));

        import.Timeline.Pick(import.Clips.Single(clip => clip.Name == "Open"));
        import.Timeline.Seek(0.4f);
        editor.Preview.Follow(import);
        Assert.Equal(("models/door.gltf#Open", 0.4f), Held(world, root));
        Frames(world, 5);
        Assert.Equal(("models/door.gltf#Open", 0.4f), Held(world, root));

        import.Timeline.Seek(0.8f);
        editor.Preview.Follow(import);
        Assert.Equal(("models/door.gltf#Open", 0.8f), Held(world, root));
        editor.Preview.Follow(import);
        Assert.Equal(("models/door.gltf#Open", 0.8f), Held(world, root));

        import.Timeline.Pick(import.Timeline.Clip);
        Assert.Null(import.Timeline.Clip);
        editor.Preview.Follow(import);
        Assert.NotEqual(root, editor.Preview.Instance);
        Assert.Null(Row(world, root));
        Assert.Null(Held(world, editor.Preview.Instance));

        ulong rebuilt = editor.Preview.Instance;
        editor.Preview.Follow(null);
        Assert.Null(editor.Preview.Shown);
        Assert.Equal(0UL, editor.Preview.Instance);
        Assert.Null(Row(world, rebuilt));
    }

    /// <summary>
    /// A model imported again - its Close ticked to loop and applied - is built again from the prefab
    /// its new import made, the one before let go of; while it imports, the one before stays.
    /// </summary>
    [Fact]
    public void AModelImportedAgainIsBuiltAgain()
    {
        (World world, EditorViewModel editor) = Project();
        editor.Models.Finish();
        editor.Show();
        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();
        editor.Preview.Follow(import);
        ulong before = editor.Preview.Instance;

        import.SetLoop("Close", true);
        Assert.True(import.Save());
        editor.Preview.Follow(import);
        Assert.Equal(before, editor.Preview.Instance);

        editor.Models.Finish();
        editor.Show();
        import.Poll();
        editor.Preview.Follow(import);
        Assert.NotEqual(before, editor.Preview.Instance);
        Assert.Null(Row(world, before));
        Assert.NotNull(Row(world, editor.Preview.Instance));
    }

    /// <summary>
    /// A model turned and moved in on, imported again at another Scale Factor, is another size under
    /// the camera, which starts over as it does for a model first shown; imported again at the same
    /// one, it stays where it was turned. Reset puts it back where it starts.
    /// </summary>
    [Fact]
    public void AModelImportedAtAnotherScaleIsSeenAfresh()
    {
        (World _, EditorViewModel editor) = Project();
        editor.Models.Finish();
        editor.Show();
        ImportViewModel import = Inspector(editor, DoorModel);
        import.Poll();
        editor.Preview.Follow(import);
        (float Yaw, float Pitch, float Zoom) start = (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom);

        editor.Preview.Orbit(40f, 20f);
        editor.Preview.ZoomBy(3f);
        (float Yaw, float Pitch, float Zoom) turned = (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom);
        Assert.NotEqual(start, turned);

        import.SetLoop("Close", true);
        Assert.True(import.Save());
        editor.Models.Finish();
        editor.Show();
        import.Poll();
        editor.Preview.Follow(import);
        Assert.Equal(turned, (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom));

        import.ScaleFactor = 3f;
        Assert.True(import.Save());
        editor.Models.Finish();
        editor.Show();
        import.Poll();
        editor.Preview.Follow(import);
        Assert.Equal(start, (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom));

        editor.Preview.Orbit(40f, 20f);
        editor.Preview.ResetView();
        Assert.Equal(start, (editor.Preview.Yaw, editor.Preview.Pitch, editor.Preview.Zoom));
    }

    /// <summary>A model not imported yet says so, and is shown once it is.</summary>
    [Fact]
    public void AModelNotImportedYetIsShownOnceItIs()
    {
        (World _, EditorViewModel editor) = Project();
        ImportViewModel import = Inspector(editor, DoorModel);

        editor.Preview.Follow(import);
        Assert.Equal("Shown once it is imported.", editor.Preview.Status);
        Assert.Null(editor.Preview.Shown);

        editor.Models.Finish();
        editor.Show();
        editor.Preview.Follow(import);
        Assert.Equal(DoorModel, editor.Preview.Shown);
        Assert.Equal(string.Empty, editor.Preview.Status);
    }

    /// <summary>
    /// A drag turns the camera round the model, the model turning with the pointer - a drag to the
    /// right takes the camera round to the model's right, its +X, so its front goes right, as the
    /// Scene view's orbit turns what it shows - and up and down only so far; the wheel moves it in and out only so far; and a drag that is no number moves
    /// nothing. The world takes every one, which it would refuse outside the limits.
    /// </summary>
    [Fact]
    public void TheCameraTurnsAndMovesInWithinItsLimits()
    {
        (World _, EditorViewModel editor) = Project();
        ModelPreview preview = editor.Preview;
        Assert.Equal((30f, 15f, 1f), (preview.Yaw, preview.Pitch, preview.Zoom));

        preview.Orbit(40f, 10f);
        Assert.Equal((50f, 20f), (preview.Yaw, preview.Pitch));
        preview.Orbit(-120f, 0f);
        Assert.Equal(350f, preview.Yaw);
        preview.Orbit(0f, 1000f);
        Assert.Equal(89f, preview.Pitch);
        preview.Orbit(0f, -1000f);
        Assert.Equal(-89f, preview.Pitch);
        preview.Orbit(float.NaN, 0f);
        Assert.Equal(350f, preview.Yaw);

        preview.ZoomBy(1f);
        Assert.Equal(0.9f, preview.Zoom, 1e-5f);
        preview.ZoomBy(100f);
        Assert.Equal(0.2f, preview.Zoom);
        preview.ZoomBy(-100f);
        Assert.Equal(5f, preview.Zoom);
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
