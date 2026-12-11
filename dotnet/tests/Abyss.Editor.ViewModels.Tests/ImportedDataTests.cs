using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's crate list: a <c>.crates</c> is made into two data assets, a small crate and a big one,
/// and then an icon of a pixel.
/// </summary>
[Imports(".crates", Title = "Crate List")]
public sealed class CrateListImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        context.AddData("Small", new ImportedDataTests.Crate { Weight = 1f, Price = 5 });
        context.AddData("Big", new ImportedDataTests.Crate { Weight = 10f, Price = 40 });
        context.AddImage("Icon", new ImportedImage(1, 1, [255, 255, 255, 255]));
    }
}

/// <summary>
/// The data assets a package's or the game's importer makes of a file: kept in the file's sidecar with
/// their kinds, read by the world under <c>file#label</c> by a reference, a key, and the file's own key
/// for the first; shown under the file in the Project panel and offered by a slot of their kind, their
/// fields in the file's Inspector, never changed there; and packed so a game played from its packs
/// alone reads them the same.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedDataTests : IDisposable
{
    private const string Kind = "Tests.Crate";
    private const string Shop = "items/shop.crates";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-data-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedDataTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "items"));
        File.WriteAllText(Path.Combine(Assets, "items", "shop.crates"), "two crates\n");
    }

    /// <summary>A kind of data asset as a game's code would declare it, described by hand where the generator would.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct Crate
    {
        public float Weight;
        public int Price;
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
    public void AnImportersDataAssetsAreKeptReadShownAndPacked()
    {
        World world = Made(Assets);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<CrateListImporter>();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        world.SceneLoader.Database = editor.Project.Database;
        editor.Refresh();
        editor.Show();
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Shop));

        // What it made, in its sidecar with each data asset's kind: what its keys are made of.
        AssetDatabase database = editor.Project.Database;
        Assert.Equal(
            [new MadeAsset("Small", ImportedKind.Data) { DataType = Kind }, new MadeAsset("Big", ImportedKind.Data) { DataType = Kind }, new MadeAsset("Icon", ImportedKind.Image)],
            AssetDatabase.Open(Assets).MadeOf(Shop));

        // Each its own identity, which the project's files name it by and find it by.
        AssetGuid file = database.IdOf(Shop);
        AssetGuid big = AssetGuid.OfPart(file, "Big");
        Assert.Equal((big, Shop + "#Big"), (database.IdOf(Shop + "#Big"), database.PathOf(big)));

        // Read by the world by a reference, by a key, and by the file's own key for the first.
        Assert.Equal(40, world.Data(new AssetRef<Crate>(big)).Price);
        Assert.Equal(10f, world.Data(new DataAddress<Crate>(Shop + "#Big", file.ToString())).Weight);
        Assert.Equal(5, world.Data(new DataAddress<Crate>(Shop, file.ToString())).Price);

        // Shown under the file, offered by a slot of their kind, their fields shown and never changed.
        AssetEntryViewModel entry = editor.Project.Entries.Single(each => each.AssetPath == Shop);
        IReadOnlyList<ProjectItemViewModel> parts = editor.Project.ImportedOf(entry);
        Assert.Equal(["Small", "Big", "Icon"], parts.Select(part => part.Name));
        Assert.Equal([Kind, Kind, null], parts.OfType<ImportedPartViewModel>().Select(part => part.DataType));
        Assert.Equal([Shop + "#Small", Shop + "#Big"], editor.Project.DataAssets(Kind));
        Assert.Empty(editor.Project.DataAssets("Tests.Other"));

        editor.Project.OpenFolder(editor.Project.FolderAt(entry.Path[..entry.Path.LastIndexOf('/')])!);
        editor.Project.Picked = editor.Project.Entries.Single(each => each.Path == entry.Path);
        editor.Show();
        ImportedFileViewModel inspected = Assert.IsType<ImportedFileViewModel>(editor.Inspector.File);
        DataAssetFileViewModel shown = inspected.DataOf("Big")!;
        Assert.True(shown.ReadOnly);
        Assert.Equal(("Crate", null), (shown.Kind, shown.Problem));
        Assert.Same(shown, inspected.DataOf("Big"));
        Assert.Null(inspected.DataOf("Icon"));

        // Packed where it is addressable, the file's own path standing for its first, and read the same
        // by a game whose folder holds nothing.
        Assert.True(database.SetAddress(Shop, new AssetAddress("items/shop")));
        editor.Show();
        editor.Pack.Start(Packed);
        editor.Textures.Finish();
        editor.Show();
        editor.Pack.Finish();
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.DataAsset, pack.Find(Shop + "#Small").Kind);
            Assert.Equal(PackEntryKind.DataAsset, pack.Find(Shop + "#Big").Kind);
            Assert.Equal(PackEntryKind.DataAsset, pack.Find(Shop).Kind);
        }

        World player = Made(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        Assert.Equal(40, player.Data(new AssetRef<Crate>(big)).Price);
        Assert.Equal(10f, player.Data(new DataAddress<Crate>("items/shop#Big", file.ToString())).Weight);
        Assert.Equal(5, player.Data(new DataAddress<Crate>("items/shop", file.ToString())).Price);
    }

    /// <summary>A world reading <paramref name="assets"/>, which has the kind of crate, made where it is not there, let go of with the test.</summary>
    private World Made(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        world.RegisterDataAsset(
            [new ComponentFieldSpec("Weight", 0, FieldKind.F32, 1), new ComponentFieldSpec("Price", 4, FieldKind.I32, 1)],
            [],
            Kind,
            "Crate",
            string.Empty,
            new Crate { Weight = 1f });
        _worlds.Add(world);
        return world;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
