using System.Buffers.Binary;
using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>A test's picture font: a <c>.picfont</c> names its page beside it, whose first 8 x 8 is its one letter, A.</summary>
[Imports(".picfont", Title = "Picture Font")]
public sealed class PictureFontFileImporter : FileImporter
{
    /// <summary>How many times any picture font has been imported, by the test that counts.</summary>
    public static int Imports;

    /// <inheritdoc/>
    public override void Import(ImportContext context)
    {
        Interlocked.Increment(ref Imports);
        var font = new ImageFont("Picture Test", size: 16, ascent: 12, descent: 4);
        int page = font.Page(context.Beside(context.ReadText().Trim()));
        font.Letter('A', page, 0, 0, 8, 8, 0, 10, 9);
        context.AddFont("Font", font);
    }
}

/// <summary>An importer of a kind the engine reads itself, which the editor passes over.</summary>
[Imports(".png")]
public sealed class StolenImageImporter : FileImporter
{
    /// <inheritdoc/>
    public override void Import(ImportContext context) => throw new InvalidOperationException("never run");
}

/// <summary>
/// The editor's imports of the files the game's and packages' importers read: imported as they are
/// found, kept in the cache and told to the world; not again while nothing changed, and again as the
/// file, a file it read beside it, or its settings change; an importer of a kind the engine reads
/// itself passed over; and a file shown as one an importer reads.
/// </summary>
[Collection(ImportedExtensionsCollection.Name)]
public sealed class FileImportsTests : IDisposable
{
    private readonly string _home = Path.Combine(Path.GetTempPath(), $"abyss-file-imports-{Guid.NewGuid():N}");

    public FileImportsTests()
    {
        Directory.CreateDirectory(Path.Combine(_home, "assets", "fonts"));
        File.WriteAllText(Path.Combine(_home, "assets", "fonts", "test.picfont"), "test-page.png\n");
        File.WriteAllBytes(Path.Combine(_home, "assets", "fonts", "test-page.png"), Page(16));
    }

    public void Dispose()
    {
        AssetShelf.ImportedExtensions = new HashSet<string>();
        try
        {
            Directory.Delete(_home, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    [Fact]
    public void AFileIsImportedAsItsImporterIsKnownAndAgainAsItChanges()
    {
        const string Font = "fonts/test.picfont";
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_home, "assets")) });
        using var schedule = new Schedule(world);
        schedule.ImportFiles<PictureFontFileImporter>().ImportFiles<StolenImageImporter>();
        AssetDatabase database = AssetDatabase.Open(Path.Combine(_home, "assets"));
        var imports = new FileImports(new Immediately(world));
        imports.Open(_home, database, () => database.Files.Select(file => file.Path));
        Assert.False(imports.Busy, "nothing imports before its importer is known");
        Assert.Equal(AssetFlavor.Unknown, AssetShelf.FlavorOf(Font));

        int before = Volatile.Read(ref PictureFontFileImporter.Imports);
        imports.Importers = world.Importers();
        Assert.True(imports.IsImporting(Font));
        Assert.Equal(AssetFlavor.Imported, AssetShelf.FlavorOf(Font));
        Assert.Equal(AssetFlavor.Image, AssetShelf.FlavorOf("fonts/test-page.png"));
        Assert.Equal(typeof(PictureFontFileImporter).FullName, imports.ImporterOf(Font)?.Name);
        Assert.Null(imports.ImporterOf("fonts/test-page.png"));
        imports.Finish(() => { });
        Assert.Null(imports.ProblemOf(Font));
        string made = imports.FontOf(Font)!;
        Assert.True(File.Exists(made));
        Assert.StartsWith(Path.Combine(_home, "cache", FileImportCache.FolderName), made, StringComparison.Ordinal);
        Assert.Equal([("Font", ImportedKind.Font)], imports.Imported(Font)!.Outputs);
        Assert.Equal(before + 1, Volatile.Read(ref PictureFontFileImporter.Imports));

        // A font, by its path under the assets, as a pack takes the fonts a sheet names.
        var project = new ProjectViewModel { Files = imports };
        project.Scan(Path.Combine(_home, "assets"), database, []);
        Assert.Equal([Font], project.Fonts);

        // What it made, in its sidecar, for its key; and an Addressable row in its Inspector.
        Assert.Equal([new MadeAsset("Font", ImportedKind.Font)], database.MadeOf(Font));
        project.OpenFolder(project.FolderAt("assets/fonts")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + Font);
        Assert.Equal(Font, Assert.IsType<ImportedFileViewModel>(project.Inspected).Address?.Path);

        // Nothing changed: nothing imported, by this or by another opening the same cache.
        imports.Sync();
        Assert.False(imports.Busy);
        var reopened = new FileImports(new Immediately(world));
        reopened.Open(_home, AssetDatabase.Open(Path.Combine(_home, "assets")), () => database.Files.Select(file => file.Path));
        reopened.Importers = world.Importers();
        Assert.False(reopened.Busy);
        Assert.Equal(made, reopened.FontOf(Font));

        // A sidecar that does not say what its current import made - written before the editor
        // kept it there - is told as the import is used, for its key.
        AssetDatabase older = AssetDatabase.Open(Path.Combine(_home, "assets"));
        Assert.True(older.SetMade(Font, []));
        var opened = new FileImports(new Immediately(world));
        opened.Open(_home, older, () => older.Files.Select(file => file.Path));
        opened.Importers = world.Importers();
        Assert.False(opened.Busy);
        Assert.Equal([new MadeAsset("Font", ImportedKind.Font)], AssetDatabase.Open(Path.Combine(_home, "assets")).MadeOf(Font));

        // Its page changed: imported again.
        File.WriteAllBytes(Path.Combine(_home, "assets", "fonts", "test-page.png"), Page(24));
        imports.Sync();
        Assert.True(imports.IsImporting(Font));
        imports.Finish(() => { });
        Assert.Equal(before + 2, Volatile.Read(ref PictureFontFileImporter.Imports));

        // Its settings changed: imported again.
        Assert.True(database.SetImporterSettings(Font, """{"Scale":2}"""));
        imports.Applied(Font);
        Assert.True(imports.IsImporting(Font));
        imports.Finish(() => { });
        Assert.Equal(before + 3, Volatile.Read(ref PictureFontFileImporter.Imports));

        // Its page gone: what went wrong is kept, and the font made before is still there.
        File.Delete(Path.Combine(_home, "assets", "fonts", "test-page.png"));
        imports.Reimport(Font);
        imports.Finish(() => { });
        Assert.Contains("test-page.png", imports.ProblemOf(Font), StringComparison.Ordinal);
    }

    /// <summary>
    /// A font an earlier import made is told to the world as the cache opens, before the game's code
    /// says what reads what: a sheet the first scene shows names it as the scene opens. Nothing is
    /// told where nothing was imported.
    /// </summary>
    [Fact]
    public void AFontAnEarlierImportMadeIsToldAsTheCacheOpens()
    {
        const string Font = "fonts/test.picfont";
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup(Path.Combine(_home, "assets")) });
        using var schedule = new Schedule(world);
        schedule.ImportFiles<PictureFontFileImporter>();
        AssetDatabase database = AssetDatabase.Open(Path.Combine(_home, "assets"));
        var fresh = new Counting(world);
        var first = new FileImports(fresh);
        first.Open(_home, database, () => database.Files.Select(file => file.Path));
        Assert.Equal(0, fresh.Posted);
        first.Importers = world.Importers();
        first.Finish(() => { });
        Assert.NotNull(first.FontOf(Font));

        var opened = new Counting(world);
        var again = new FileImports(opened);
        again.Open(_home, AssetDatabase.Open(Path.Combine(_home, "assets")), () => database.Files.Select(file => file.Path));
        Assert.Equal(1, opened.Posted);
    }

    /// <summary>
    /// What files were imported from is kept apart from what textures were: each record written, the
    /// other's written after it, both are there when the cache is opened again.
    /// </summary>
    [Fact]
    public void ItsRecordIsKeptApartFromTheTextures()
    {
        var textures = new TextureCache();
        var files = new FileImportCache();
        Assert.True(textures.Open(_home));
        Assert.True(files.Open(_home));
        var texture = new AssetGuid(Guid.NewGuid());
        var file = new AssetGuid(Guid.NewGuid());
        var written = new DateTime(2026, 12, 11, 5, 0, 0, DateTimeKind.Utc);
        var settings = new ImportSettings(default, ImportColor.Linear, default, default, MaxSize: 32, Compression: ImportCompression.HighQuality);
        var made = new CachedTexture("art/a.png", 1234, written, "ab12", settings.PixelSettings(), TextureImporter.Version, new ImportedTexture(32, 16, 6, ImportedFormat.Rgba8, 2728, 64, 32));
        textures.Record(texture, made);
        files.Record(file, new CachedImport("fonts/test.picfont", 14, written, "cd34", typeof(PictureFontFileImporter).FullName!, 1, string.Empty, [], [("Font", ImportedKind.Font)], []));
        textures.Record(texture, made);

        var texturesAgain = new TextureCache();
        var filesAgain = new FileImportCache();
        Assert.True(texturesAgain.Open(_home));
        Assert.True(filesAgain.Open(_home));
        Assert.Equal(made, texturesAgain.Of(texture));
        Assert.Equal("cd34", filesAgain.Of(file)?.Hash);
        Assert.Equal([("Font", ImportedKind.Font)], filesAgain.Of(file)!.Outputs);
    }

    /// <summary>A page of <paramref name="width"/> x 8, white and opaque.</summary>
    private static byte[] Page(int width)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < 8; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < width; x++)
            {
                raw.Write([255, 255, 255, 255]);
            }
        }

        using var packed = new MemoryStream();
        using (var zlib = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw.ToArray());
        }

        using var png = new MemoryStream();
        png.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A]);
        byte[] header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 8);
        header[8] = 8;
        header[9] = 6;
        Chunk(png, "IHDR", header);
        Chunk(png, "IDAT", packed.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void Chunk(Stream png, string type, byte[] data)
    {
        Span<byte> length = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
        png.Write(length);
        byte[] typed = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        png.Write(typed);
        uint crc = 0xFFFFFFFFu;
        foreach (byte b in typed)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(length, crc ^ 0xFFFFFFFFu);
        png.Write(length);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>A gateway doing what is posted at once, counting it.</summary>
    private sealed class Counting(World world) : IEngineGateway
    {
        public int Posted { get; private set; }

        public void Post(Action<World> work)
        {
            Posted++;
            work(world);
        }
    }
}

/// <summary>
/// The tests that set what the Project panel takes for a file an importer reads, which is the
/// editor's one at a time: run one after another.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ImportedExtensionsCollection
{
    /// <summary>The collection's name.</summary>
    public const string Name = "Imported extensions";
}
