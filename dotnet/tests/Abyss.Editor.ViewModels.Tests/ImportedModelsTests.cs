using System.Numerics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's boulders: a <c>.boulders</c> is made into a quad, a triangle, a stone material whose color
/// texture is a grain image the same import made, and that image.
/// </summary>
[Imports(".boulders", Title = "Boulders")]
public sealed class BoulderImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        Vector3[] quad = [new(0, 0, 0), new(1, 0, 0), new(1, 1, 0), new(0, 1, 0)];
        context.AddMesh("Rock", new ImportedMeshData(quad, [0, 1, 2, 0, 2, 3]));
        context.AddMesh("Pebble", new ImportedMeshData(quad[..3], [0, 1, 2]));
        var stone = new ImportedMaterial();
        stone.Set(Shaders.Standard.Color, new Color(1f, 0f, 0f));
        stone.SetTexture(StandardTexture.Color, context.Path + "#Grain");
        context.AddMaterial("Stone", stone);
        context.AddImage("Grain", new ImportedImage(1, 1, [255, 255, 255, 255]));
    }
}

/// <summary>
/// The meshes and materials a package's or the game's importer makes of a file: kept in the file's
/// sidecar, read by the world under <c>file#label</c> and the file's own path for the first, shown
/// under the file in the Project panel and offered by an entity's Mesh and Material slots, said in the
/// file's Inspector, and packed so a game played from its packs alone reads them the same.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedModelsTests : IDisposable
{
    private const string Boulders = "props/field.boulders";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-models-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedModelsTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "props"));
        File.WriteAllText(Path.Combine(Assets, "props", "field.boulders"), "two boulders\n");
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Packed => Path.Combine(_game, "build", Pack.Main);

    public void Dispose()
    {
        AssetShelf.ImportedExtensions = new HashSet<string>();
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

    [Fact]
    public void AnImportersMeshesAndMaterialsAreKeptReadShownAndPacked()
    {
        World world = Made(Assets);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<BoulderImporter>();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        editor.Refresh();
        editor.Show();
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Boulders));

        // What it made, in its sidecar.
        Assert.Equal(
            [new MadeAsset("Rock", ImportedKind.Mesh), new MadeAsset("Pebble", ImportedKind.Mesh), new MadeAsset("Stone", ImportedKind.Material), new MadeAsset("Grain", ImportedKind.Image)],
            AssetDatabase.Open(Assets).MadeOf(Boulders));

        // Read by the world under file#label, the file's own path standing for its first.
        Assert.Equal((4, 3, 4), (Corners(world, Boulders + "#Rock"), Corners(world, Boulders + "#Pebble"), Corners(world, Boulders)));
        MaterialId stone = world.LoadMaterial(Boulders + "#Stone");
        Assert.Equal((1f, 0f), (world.SpecOf(stone).BaseColor.R, world.SpecOf(stone).BaseColor.G));

        // Shown under the file, offered by the slots, said in its Inspector.
        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.AssetPath == Boulders);
        IReadOnlyList<ProjectItemViewModel> parts = editor.Project.ImportedOf(entry);
        Assert.Equal(["Rock", "Pebble", "Stone", "Grain"], parts.Select(part => part.Name));
        Assert.Equal(new ImportedMeshInfo(4, 2), parts.OfType<ImportedPartViewModel>().First().Mesh);
        Assert.Equal([Boulders + "#Rock", Boulders + "#Pebble"], editor.Project.ImportedMeshParts);
        Assert.Equal([Boulders + "#Stone"], editor.Project.ImportedMaterialParts);
        Assert.Contains(editor.MeshChoices(), choice => choice.Key == Boulders + "#Rock" && choice.Shown == "field › Rock");
        editor.Project.OpenFolder(editor.Project.FolderAt(entry.Path[..entry.Path.LastIndexOf('/')])!);
        editor.Project.Picked = editor.Project.Entries.Single(each => each.Path == entry.Path);
        editor.Show();
        ImportedFileViewModel inspected = Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
        Assert.Equal((new ImportedMeshInfo(3, 1), null), (inspected.MeshOf("Pebble"), inspected.ShaderOf("Stone")));

        // Packed with the file, each under its name, the file's own path standing for its first, and
        // read the same by a game whose folder holds nothing.
        Assert.True(editor.Project.Database.SetAddress(Boulders, new AssetAddress("props/field")));
        editor.Show();
        editor.Pack.Start(Packed);
        editor.Textures.Finish();
        editor.Show();
        editor.Pack.Finish();
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Mesh, pack.Find(Boulders + "#Rock").Kind);
            Assert.Equal(PackEntryKind.Mesh, pack.Find(Boulders + "#Pebble").Kind);
            Assert.Equal(PackEntryKind.Material, pack.Find(Boulders + "#Stone").Kind);
            Assert.Equal(PackEntryKind.Mesh, pack.Find(Boulders).Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find(Boulders + "#Grain").Kind);
        }

        World player = Made(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal((3, 4), (Corners(player, Boulders + "#Pebble"), Corners(player, Boulders)));
        MaterialId packed = player.LoadMaterial(Boulders + "#Stone");
        Until(player, () => player.StateOf(packed) != AssetState.Loading);
        Assert.Equal((1f, 0f), (player.SpecOf(packed).BaseColor.R, player.SpecOf(packed).BaseColor.G));
    }

    /// <summary>A world reading <paramref name="assets"/>, made where it is not there, let go of with the test.</summary>
    private World Made(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>How many corners the mesh at <paramref name="path"/> has, once it is in.</summary>
    private static int Corners(World world, string path)
    {
        MeshId mesh = world.LoadMesh(path);
        Until(world, () => world.StateOf(mesh) != AssetState.Loading);
        Assert.Equal(AssetState.Loaded, world.StateOf(mesh));
        return world.MeshGeometry(mesh)?.Positions.Length ?? 0;
    }

    private static void Until(World world, Func<bool> done)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline && !done())
        {
            world.Tick();
            Thread.Sleep(0);
        }

        Assert.True(done(), "it came to be");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
