using System.Collections.Concurrent;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A store page's model as the Package Manager shows it: downloaded once, imported beside its download, and built in no
/// scene, the engine's, drawn from its import under a path no project file has.
/// </summary>
public sealed class StoreModelTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-store-model-{Guid.NewGuid():N}");
    private readonly ConcurrentDictionary<string, int> _downloads = new(StringComparer.Ordinal);
    private readonly World _world;

    public StoreModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "assets"));
        _world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_root, "assets")) });
    }

    private string MediaFolder => Path.Combine(_root, "media");

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Shown, a model is its poster until it is asked for; asked for, it is downloaded, imported beside its download by
    /// this importer, and built in no scene, the engine's, its meshes read from its import; turned, the camera goes
    /// round it; let go of, its instance goes; and asked for again, neither downloaded nor imported again.
    /// </summary>
    [Fact]
    public void AModelIsDownloadedAndImportedOnceAndShownApart()
    {
        StoreModel model = Model();
        StoreMedia cube = Media("cube");

        model.Follow(cube);
        Assert.Same(cube, model.Shown);
        Assert.False(model.Showing);
        Assert.False(model.Fetching || model.Importing);

        model.Show();
        Until(model, cube, () => model.Showing);
        Assert.Null(model.Problem);
        ulong root = model.Instance;
        EntityRow shown = Assert.NotNull(Row(root));
        Assert.Equal(SceneId.None, shown.Scene);
        Assert.True(shown.Flags.HasFlag(EntityKind.Engine), "the engine's");

        // Its meshes, under a path in a package no file is of, read from the import.
        (MeshId Mesh, MaterialId Material) drawn = model.Parts.Values.Select(_world.MeshOf).OfType<(MeshId, MaterialId)>().First();
        Assert.StartsWith($"{StoreModel.Package}://models/", _world.PathOf(drawn.Mesh), StringComparison.Ordinal);
        Until(model, cube, () => _world.MeshGeometry(drawn.Mesh) is { Positions.Length: > 0 });
        string imports = Path.Combine(MediaFolder, "models", ModelImporter.Version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        string artifact = Assert.Single(Directory.GetFiles(imports, "*" + ModelImporter.Extension));
        DateTime imported = File.GetLastWriteTimeUtc(artifact);

        model.Orbit(10f, 5f);
        Assert.Equal((35f, 17.5f), (model.Yaw, model.Pitch));
        model.ZoomBy(1f);
        Assert.Equal(0.9f, model.Zoom, 3);

        model.Follow(null);
        Assert.Null(model.Shown);
        Assert.False(model.Showing);
        Assert.Equal(0UL, model.Instance);
        Assert.Null(Row(root));
        Assert.Equal((30f, 15f, 1f), (model.Yaw, model.Pitch, model.Zoom));

        model.Follow(cube);
        model.Show();
        Until(model, cube, () => model.Showing);
        Assert.NotEqual(0UL, model.Instance);
        Assert.Equal(1, _downloads["cube"]);
        Assert.Equal(imported, File.GetLastWriteTimeUtc(artifact));
    }

    /// <summary>
    /// A model let go of while it is imported is not shown as the import lands, and asked for again meanwhile waits for
    /// that import; one that cannot be downloaded, or is no model, says why and shows its poster.
    /// </summary>
    [Fact]
    public void AModelThatCannotBeShownSaysWhy()
    {
        StoreModel model = Model();
        StoreMedia cube = Media("cube");
        model.Follow(cube);
        model.Show();
        model.Follow(null);
        model.Follow(cube);
        model.Show();
        Until(model, cube, () => model.Showing || model.Problem is not null);
        Assert.Null(model.Problem);

        model.Follow(cube);
        model.Follow(null);
        model.Follow(cube);
        model.Show();
        model.Follow(null);
        Thread.Sleep(200);
        model.Follow(null);
        Assert.Equal(0UL, model.Instance);
        Assert.False(model.Showing);

        StoreMedia lost = Media("lost");
        model.Follow(lost);
        model.Show();
        Until(model, lost, () => model.Problem is not null);
        Assert.Equal("lost.glb could not be downloaded: 404 Not Found.", model.Problem);
        Assert.False(model.Showing);

        StoreMedia noise = Media("noise");
        model.Follow(noise);
        Assert.Null(model.Problem);
        model.Show();
        Until(model, noise, () => model.Problem is not null);
        Assert.StartsWith("The model could not be imported: ", model.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain(MediaFolder, model.Problem, StringComparison.OrdinalIgnoreCase);
        Assert.False(model.Showing);
        Assert.Equal(0UL, model.Instance);
    }

    private StoreModel Model()
    {
        var files = new StoreMediaFiles(MediaFolder, (url, file, most, _) =>
        {
            string name = Path.GetFileNameWithoutExtension(url.AbsolutePath);
            _downloads.AddOrUpdate(name, 1, (_, count) => count + 1);
            Assert.Equal(StoreModel.MostBytes, most);
            switch (name)
            {
                case "cube":
                    File.Copy(Sample(Path.Combine("morph-cube", "morph-cube.glb")), file, overwrite: true);
                    break;
                case "noise":
                    File.WriteAllBytes(file, "not a model at all"u8.ToArray());
                    break;
                default:
                    throw new SiteException($"{name}.glb could not be downloaded: 404 Not Found.");
            }

            return Task.CompletedTask;
        });
        return new StoreModel(new Immediately(_world), () => files);
    }

    private static StoreMedia Media(string name) =>
        new(name, StoreMediaKind.Model, new Uri($"https://media.test/{name}.glb?signed=1"), new Uri($"https://media.test/{name}.png"), name, null, null, null, [], 100);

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

    /// <summary>The engine's row for an entity, or null for one that is not there.</summary>
    private EntityRow? Row(ulong entity)
    {
        _world.Entities(0, [], out int total);
        var rows = new EntityRow[total];
        int written = _world.Entities(0, rows, out _);
        return rows.Take(written).Where(row => row.Id == entity).Cast<EntityRow?>().FirstOrDefault();
    }

    /// <summary>Follows the model a frame at a time until <paramref name="done"/>, as the Package Manager does.</summary>
    private void Until(StoreModel model, StoreMedia shown, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline && !done())
        {
            model.Follow(shown);
            _world.RunBevyFrame();
            _world.Tick();
            Thread.Sleep(2);
        }

        Assert.True(done(), "it never happened");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
