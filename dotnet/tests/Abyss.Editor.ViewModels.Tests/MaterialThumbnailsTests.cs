using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A material's tile pictured as the engine drew it on a sphere, kept in the project's cache by
/// identity with what it was drawn from: shown at once where it was drawn as the material is,
/// shown while it is drawn again once the material or an image it names changes, and drawn not at
/// all by a world that draws nothing.
/// </summary>
/// <remarks>Tests draw nothing, so a picture the engine would write is written here, as it writes one.</remarks>
public sealed class MaterialThumbnailsTests : IDisposable
{
    private const string Rock = "materials/rock.mat";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-material-thumbnails-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public MaterialThumbnailsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "materials"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.WriteAllBytes(Path.Combine(Assets, "materials", "rock.png"), PackedTextureTests.Gray(2, 90));
        File.WriteAllText(Path.Combine(Assets, Rock), """
            {
              "abyssMaterial": 1,
              "textures": { "base_color": "materials/rock.png" },
              "values": { "base_color": [1, 0.5, 0.25, 1] }
            }
            """);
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

    private (World World, EditorViewModel Editor) Project()
    {
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });
        _worlds.Add(world);
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        return (world, editor);
    }

    /// <summary>Writes the picture of <paramref name="path"/> as the engine would once it drew it as it is now.</summary>
    private static string Drawn(MaterialThumbnails pictures, string path)
    {
        string file = pictures.FileOf(path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, PackedTextureTests.Gray(4, 200));
        File.WriteAllText(MaterialThumbnails.StampFileOf(file), pictures.StampOf(path));
        return file;
    }

    /// <summary>The project's entities, as the engine counts them.</summary>
    private static int Entities(World world)
    {
        world.Entities(0, [], out int total);
        return total;
    }

    /// <summary>
    /// A material drawn as it is, its picture kept by its identity in the cache's thumbnails, is
    /// pictured at once - smooth, as a picture drawn is - and not drawn again; its file changed, its
    /// picture is shown while it is asked to be drawn again; and so it is once an image it names
    /// changes.
    /// </summary>
    [Fact]
    public void AMaterialDrawnAsItIsIsPicturedAtOnceAndAskedForAgainOnceItChanges()
    {
        (World _, EditorViewModel editor) = Project();
        MaterialThumbnails pictures = editor.MaterialPictures;
        string id = editor.Project.Database.IdOf(Rock).ToString();
        Assert.Equal(Path.Combine(_game, "cache", "thumbnails", id[..2], id + ".png"), pictures.FileOf(Rock));
        string file = Drawn(pictures, Rock);
        string stamp = pictures.StampOf(Rock);

        (World _, EditorViewModel again) = Project();
        Assert.Equal((file, stamp), again.MaterialPictures.PictureOf(Rock));
        Assert.False(again.MaterialPictures.Busy, "drawn as it is");

        ProjectViewModel project = again.Project;
        project.OpenFolder(project.FolderAt("assets/materials")!);
        ProjectItemViewModel tile = project.Entries.Single(entry => entry.Path == "assets/" + Rock);
        Assert.Null(project.ThumbnailOf(tile));
        project.Thumbnails.Finish();
        Thumbnail picture = Assert.IsType<Thumbnail>(project.ThumbnailOf(tile));
        Assert.False(picture.Exact, "drawn smooth at any size");

        File.AppendAllText(Path.Combine(Assets, Rock), "\n");
        File.SetLastWriteTimeUtc(Path.Combine(Assets, Rock), DateTime.UtcNow.AddMinutes(1));
        again.MaterialPictures.Sync();
        Assert.Equal((file, stamp), again.MaterialPictures.PictureOf(Rock));
        Assert.True(again.MaterialPictures.Busy, "asked to be drawn again");

        string changed = again.MaterialPictures.StampOf(Rock);
        File.WriteAllBytes(Path.Combine(Assets, "materials", "rock.png"), PackedTextureTests.Gray(4, 10));
        File.SetLastWriteTimeUtc(Path.Combine(Assets, "materials", "rock.png"), DateTime.UtcNow.AddMinutes(2));
        Assert.NotEqual(changed, again.MaterialPictures.StampOf(Rock));
    }

    /// <summary>
    /// A material its inspector saved - a value changed, or its shader - is asked to be drawn again
    /// as it is saved, though the editor reads nothing else of a file it wrote itself, and its
    /// picture is shown meanwhile.
    /// </summary>
    [Fact]
    public void AMaterialItsInspectorSavedIsAskedToBeDrawnAgain()
    {
        (World _, EditorViewModel first) = Project();
        string file = Drawn(first.MaterialPictures, Rock);
        string stamp = first.MaterialPictures.StampOf(Rock);

        (World _, EditorViewModel editor) = Project();
        MaterialThumbnails pictures = editor.MaterialPictures;
        Assert.Equal((file, stamp), pictures.PictureOf(Rock));
        Assert.False(pictures.Busy, "drawn as it is");

        editor.Saver.Root = Assets;
        Assert.True(editor.Saver.Write(Rock, """{ "abyssMaterial": 1, "values": { "metallic": 1 } }"""));
        File.SetLastWriteTimeUtc(Path.Combine(Assets, Rock), DateTime.UtcNow.AddMinutes(1));
        editor.MaterialSaved(Rock);

        Assert.Equal((file, stamp), pictures.PictureOf(Rock));
        Assert.True(pictures.Busy, "asked to be drawn again");
    }

    /// <summary>
    /// A material never drawn has no picture, its tile its icon, and is asked to be drawn, once the
    /// image it names is imported: nothing is made for it while it is. A world that draws nothing
    /// then draws none, and leaves no sphere behind.
    /// </summary>
    [Fact]
    public void AMaterialWaitsForItsImagesAndAWorldThatDrawsNothingLeavesNoSphere()
    {
        (World world, EditorViewModel editor) = Project();
        MaterialThumbnails pictures = editor.MaterialPictures;
        Assert.Null(pictures.PictureOf(Rock));
        Assert.True(pictures.Busy);

        int before = Entities(world);
        Assert.True(editor.Textures.IsImporting("materials/rock.png"));
        pictures.Pump();
        Assert.Equal(before, Entities(world));
        Assert.True(pictures.Busy, "waiting for its image");

        editor.Textures.Finish();
        editor.Textures.Pump();
        Assert.False(editor.Textures.IsImporting("materials/rock.png"));
        before = Entities(world);
        pictures.Pump();
        Assert.False(pictures.Busy, "asked of the engine, which draws nothing");
        Assert.Equal(before, Entities(world));
        Assert.Null(pictures.PictureOf(Rock));
        Assert.False(File.Exists(pictures.FileOf(Rock)));
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
