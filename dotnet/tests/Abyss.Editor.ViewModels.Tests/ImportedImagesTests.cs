using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A test's swatch: a <c>.swatch</c> is made into a sheet 16 x 8, its left half red and its right blue,
/// cut into Left and Right, drawn eight pixels a unit; then a white dot of its own.
/// </summary>
[Imports(".swatch", Title = "Swatch")]
public sealed class SwatchImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        byte[] pixels = new byte[16 * 8 * 4];
        for (int at = 0; at < 16 * 8; at++)
        {
            bool left = at % 16 < 8;
            pixels[(at * 4) + (left ? 0 : 2)] = 255;
            pixels[(at * 4) + 3] = 255;
        }

        var sheet = new ImportedImage(16, 8, pixels) { Filter = ImportFilter.Point, PixelsPerUnit = 8 };
        sheet.Slice("Left", 0, 0, 8, 8);
        sheet.Slice("Right", 8, 0, 8, 8);
        context.AddImage("Sheet", sheet);
        context.AddImage("Dot", new ImportedImage(1, 1, [255, 255, 255, 255]));
    }
}

/// <summary>
/// The images a package's or the game's importer makes of a file: kept in the file's sidecar with
/// their slices, told to the world under <c>file#label</c> and the file's own path naming the first,
/// shown under the file in the Project panel, and packed so a game played from its packs alone draws
/// a slice of one at its size.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class ImportedImagesTests : IDisposable
{
    private const string Hero = "sprites/hero.swatch";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-imported-images-{Guid.NewGuid():N}");
    private readonly List<World> _worlds = [];

    public ImportedImagesTests()
    {
        Directory.CreateDirectory(Path.Combine(Assets, "sprites"));
        File.WriteAllText(Path.Combine(Assets, "sprites", "hero.swatch"), "two halves\n");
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
    public void AnImportersImagesAreKeptToldShownAndPacked()
    {
        World world = Made(Assets);
        using var schedule = new Schedule(world);
        schedule.ImportFiles<SwatchImporter>();
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(Assets, AssetDatabase.Open(Assets), ["scripts"]);
        editor.Files.Importers = world.Importers();
        editor.Files.Finish(() => { });
        Assert.Null(editor.Files.ProblemOf(Hero));

        // What it made, in its sidecar with the slices of each: what its keys are made of.
        Assert.Equal(
            [new MadeAsset("Sheet", ImportedKind.Image, ["Left", "Right"]), new MadeAsset("Dot", ImportedKind.Image)],
            AssetDatabase.Open(Assets).MadeOf(Hero));

        // Each image told the world under file#label, the file's own path naming its first, slices and all.
        ulong sprite = Sprite(world);
        Assert.True(world.SetSpriteImage(sprite, new SliceAddress(Hero + "#Sheet", "Right")));
        Assert.Equal(new System.Numerics.Vector2(1, 1), world.SpriteSize(sprite));
        Assert.True(world.SetSpriteImage(sprite, new SliceAddress(Hero, "Left")));
        Assert.Equal(new System.Numerics.Vector2(1, 1), world.SpriteSize(sprite));
        Assert.Equal(AssetState.Loaded, world.StateOf(world.LoadImage(Hero + "#Dot")));

        // Shown under the file: each image, the sheet's slices after it.
        AssetEntryViewModel file = editor.Project.Entries.Single(entry => entry.AssetPath == Hero);
        Assert.True(editor.Project.CanUnfold(file));
        IReadOnlyList<ProjectItemViewModel> parts = editor.Project.ImportedOf(file);
        Assert.Equal(["Sheet", "Left", "Right", "Dot"], parts.Select(part => part.Name));
        ImportedPartViewModel sheet = Assert.IsType<ImportedPartViewModel>(parts[0]);
        Assert.Equal((Hero + "#Sheet", 16, 8), (sheet.Reference, sheet.Picture?.Width, sheet.Picture?.Height));
        SliceEntryViewModel right = Assert.IsType<SliceEntryViewModel>(parts[2]);
        Assert.Equal((Hero + "#Sheet", true, (8, 0, 8, 8)), (right.ImagePath, right.Imported, (right.Slice.X, right.Slice.Y, right.Slice.Width, right.Slice.Height)));
        Assert.Same(parts, editor.Project.ImportedOf(file));
        Assert.Same(parts, editor.Project.ImportedOf(file.Path));

        // What a sprite's slot offers and names, and the Animation window shows, of them.
        Assert.Equal([Hero + "#Sheet", Hero + "#Dot"], editor.Project.ImportedImageParts);
        Assert.Equal(["Left", "Right"], editor.Project.SlicedSheetOf(Hero + "#Sheet")?.Slices.Select(slice => slice.Name));
        Assert.Null(editor.Project.SlicedSheetOf(Hero + "#Dot"));
        Assert.Equal(2, editor.Project.SheetOf(Hero + "#Sheet").Slices.Count);
        Assert.EndsWith(".Sheet.png", editor.Project.PictureFileOf(Hero + "#Sheet"), StringComparison.Ordinal);
        Assert.Equal(((uint)16, (uint)8), editor.AnimationWindow.PictureOf(Hero + "#Sheet") is { } picture ? (picture.SourceWidth, picture.SourceHeight) : default);

        // Packed as its images where it is addressable, the file's own path standing for its first.
        Assert.True(editor.Project.Database.SetAddress(Hero, new AssetAddress("sprites/hero")));
        editor.Show();
        editor.Pack.Start(Packed);
        editor.Textures.Finish();
        editor.Show();
        editor.Pack.Finish();
        Assert.NotNull(editor.Pack.Last?.Written);
        using (Pack pack = Pack.Open(Packed))
        {
            Assert.Equal(PackEntryKind.Image, pack.Find(Hero + "#Sheet").Kind);
            Assert.Equal(PackEntryKind.SpriteSheet, pack.Find(Hero + "#Sheet" + PackBuilder.SheetSuffix).Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find(Hero + "#Dot").Kind);
            Assert.Equal(PackEntryKind.None, pack.Find(Hero + "#Dot" + PackBuilder.SheetSuffix).Kind);
            Assert.Equal(PackEntryKind.Image, pack.Find(Hero).Kind);
            Assert.Equal(PackEntryKind.SpriteSheet, pack.Find(Hero + PackBuilder.SheetSuffix).Kind);
        }

        // A game whose folder holds nothing draws a slice of it from the pack, by either name.
        World player = Made(Path.Combine(_game, "player", "assets"));
        player.MountPack(Packed);
        ImageId packed = player.LoadImage(Hero + "#Sheet");
        ImageId own = player.LoadImage(Hero);
        for (int step = 0; step < 2_000 && (player.StateOf(packed) != AssetState.Loaded || player.StateOf(own) != AssetState.Loaded); step++)
        {
            player.Tick();
            Thread.Sleep(0);
        }

        ulong drawn = Sprite(player);
        Assert.True(player.SetSpriteImage(drawn, packed, "Right"));
        Assert.Equal(new System.Numerics.Vector2(1, 1), player.SpriteSize(drawn));
        Assert.True(player.SetSpriteImage(drawn, own, "Left"));
        Assert.Equal(new System.Numerics.Vector2(1, 1), player.SpriteSize(drawn));
    }

    /// <summary>A world reading <paramref name="assets"/>, made where it is not there, let go of with the test.</summary>
    private World Made(string assets)
    {
        Directory.CreateDirectory(assets);
        World world = World.Create(new WorldSetup { Assets = new AssetSetup(assets) });
        _worlds.Add(world);
        return world;
    }

    /// <summary>An entity of the world's with a transform, for a sprite to be given.</summary>
    private static ulong Sprite(World world)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
