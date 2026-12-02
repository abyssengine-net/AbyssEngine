using System.Buffers.Binary;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Packed textures: a file of four channels the editor writes and reads back; made by the Create menu
/// or of picked images, each in the channel its name says, imported as numbers; its channels edited
/// where it is inspected and imported again; and imported again as an image it reads changes, the
/// image found by its identity once moved.
/// </summary>
public sealed class PackedTextureTests : IDisposable
{
    private const string Roughness = "textures/Road_Roughness.png";
    private const string Metallic = "textures/Road_Metallic.png";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-packed-textures-{Guid.NewGuid():N}");

    public PackedTextureTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "textures"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
    }

    private string Assets => Path.Combine(_game, "assets");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_game, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private World Project() => World.Create(new WorldSetup { Assets = new AssetSetup(Assets) });

    /// <summary>An editor on the game's world, its project browser on the game's folders: which opens the cache.</summary>
    private static EditorViewModel Editor(World world, string assets)
    {
        var editor = new EditorViewModel(new Immediately(world));
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts"]);
        return editor;
    }

    /// <summary>Lets every import under way land, and takes them.</summary>
    private static void Landed(EditorViewModel editor)
    {
        editor.Textures.Finish();
        editor.Show();
    }

    private static ImportViewModel Inspector(EditorViewModel editor, string path)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/textures")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + path);
        return Assert.IsType<ImportViewModel>(project.Inspected);
    }

    /// <summary>The value the import of <paramref name="path"/> holds in <paramref name="channel"/>, at its first texel.</summary>
    private static byte Shown(EditorViewModel editor, string path, PreviewChannel channel) =>
        TextureImporter.Preview(Assert.IsType<string>(editor.Textures.ArtifactOf(path)), 0, 0, channel, 8).Pixels[0];

    /// <summary>Writes the two maps, gray, eight texels square.</summary>
    private void Maps(byte roughness = 100, byte metallic = 255)
    {
        File.WriteAllBytes(Path.Combine(Assets, Roughness), Gray(8, roughness));
        File.WriteAllBytes(Path.Combine(Assets, Metallic), Gray(8, metallic));
    }

    /// <summary>
    /// A packed texture's file is read back as it was written - its layout, each channel's image by
    /// identity and path, which of its channels, turned over, and its number - what it does not say as a
    /// new one says, a number held from 0 to 1; one of another version is none.
    /// </summary>
    [Fact]
    public void APackedTexturesFileIsReadBackAsItWasWritten()
    {
        var file = new PackedTextureFile
        {
            Layout = PackedTextureLayout.Orm,
            Green = new PackedTextureChannel { Id = AssetGuid.Parse("235b30a147cf41efbd623ef56e1f1240"), Texture = "maps/rock.png", From = PackedChannelSource.Alpha, Invert = true },
            Blue = new PackedTextureChannel { Value = 0.25f },
        };

        Assert.Equal(file, PackedTextureFile.Read(file.ToJson()));
        string json = file.ToJson();
        Assert.Contains("\"layout\": \"orm\"", json, StringComparison.Ordinal);
        Assert.Contains("\"from\": \"alpha\"", json, StringComparison.Ordinal);
        Assert.True(file.Green.Filled);
        Assert.False(file.Blue.Filled);

        Assert.Equal(new PackedTextureFile(), PackedTextureFile.Read(PackedTextureFile.New));
        Assert.Equal(new PackedTextureFile(), PackedTextureFile.Read("""{ "abyssPackedTexture": 1 }"""));
        Assert.Equal(1f, PackedTextureFile.Read("""{ "abyssPackedTexture": 1, "red": { "value": 3 } }""")?.Red.Value);
        Assert.Null(PackedTextureFile.Read("""{ "abyssPackedTexture": 2 }"""));
        Assert.Null(PackedTextureFile.Read("[ 1 ]"));
    }

    /// <summary>
    /// Images packed go to the channel their names say - roughness green, smoothness and gloss green
    /// turned over, metallic blue, occlusion and AO red - the rest to the first free of green, blue, red
    /// and alpha; laid out for what reads them, and named after the start their names share.
    /// </summary>
    [Fact]
    public void ImagesPackedGoWhereTheirNamesSay()
    {
        PackedTextureFile road = PackedTextureFile.Guessed([("road/Road_Metallness.png", AssetGuid.None), ("road/Road_Roughness.png", AssetGuid.None)]);
        Assert.Equal((PackedTextureLayout.MetallicRoughness, "road/Road_Roughness.png", "road/Road_Metallness.png"), (road.Layout, road.Green.Texture, road.Blue.Texture));
        Assert.Equal("Road_MetallicRoughness", PackedTextureFile.NameOf(["Road_Metallness", "Road_Roughness"], road.Layout));

        PackedTextureFile rock = PackedTextureFile.Guessed([("Rock_Smoothness.png", AssetGuid.None), ("Rock_AO.png", AssetGuid.None), ("Rock_Metal.png", AssetGuid.None)]);
        Assert.Equal((PackedTextureLayout.Orm, "Rock_AO.png", "Rock_Smoothness.png", true, "Rock_Metal.png"), (rock.Layout, rock.Red.Texture, rock.Green.Texture, rock.Green.Invert, rock.Blue.Texture));
        Assert.Equal("Rock_ORM", PackedTextureFile.NameOf(["Rock_Smoothness", "Rock_AO", "Rock_Metal"], rock.Layout));

        PackedTextureFile plain = PackedTextureFile.Guessed([("a.png", AssetGuid.None), ("b.png", AssetGuid.None), ("c.png", AssetGuid.None)]);
        Assert.Equal((PackedTextureLayout.Custom, "a.png", "b.png", "c.png"), (plain.Layout, plain.Green.Texture, plain.Blue.Texture, plain.Red.Texture));
        Assert.Null(PackedTextureFile.NameOf(["a", "b", "c"], plain.Layout));
        Assert.Equal("Road_MetallicRoughness", PackedTextureFile.NameOf(["Road_Roughness"], PackedTextureLayout.MetallicRoughness));
    }

    /// <summary>
    /// The Create menu's Packed Texture makes one in the open folder of the assets, of ones, imported as
    /// numbers, at once, one block of them; it is made nowhere else.
    /// </summary>
    [Fact]
    public void TheCreateMenuMakesAPackedTextureOfNumbers()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;

        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.NotNull(project.Making.WhyNoPackedTexture);
        Assert.Null(project.Making.NewPackedTexture());

        project.OpenFolder(project.FolderAt("assets/textures")!);
        Assert.True(project.Making.NewPackedTexture()?.Done);

        const string made = "textures/NewPackedTexture.texture";
        Assert.Equal(PackedTextureFile.New, File.ReadAllText(Path.Combine(Assets, made)));
        Assert.Equal(ImportColor.Linear, project.Database.SettingsOf(made).Color);
        Landed(editor);
        Assert.Null(editor.Textures.ProblemOf(made));
        Assert.Equal((4u, 4u), editor.Textures.Imported(made)?.Made is { } import ? (import.Width, import.Height) : default);
        Assert.Equal((byte)255, Shown(editor, made, PreviewChannel.Green));
    }

    /// <summary>
    /// Picked images are packed into a packed texture named after them, each in the channel its name
    /// says, by identity and path, imported as numbers at their size; what is no image a channel reads,
    /// or more than four, is not packed, saying why.
    /// </summary>
    [Fact]
    public void PickedImagesArePackedIntoOne()
    {
        Maps();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;
        Landed(editor);
        project.OpenFolder(project.FolderAt("assets/textures")!);

        Assert.NotNull(project.Making.WhyNotPacked([]));
        Assert.NotNull(project.Making.WhyNotPacked([Roughness, Metallic, Roughness, Metallic, Roughness]));
        Assert.Null(project.Making.WhyNotPacked([Metallic, Roughness]));
        Assert.True(project.Making.PackTextures([Metallic, Roughness])?.Done);

        const string made = "textures/Road_MetallicRoughness.texture";
        PackedTextureFile packed = Assert.IsType<PackedTextureFile>(PackedTextureFile.Read(File.ReadAllText(Path.Combine(Assets, made))));
        Assert.Equal((project.Database.IdOf(Roughness), Roughness), (packed.Green.Id, packed.Green.Texture));
        Assert.Equal((project.Database.IdOf(Metallic), Metallic), (packed.Blue.Id, packed.Blue.Texture));
        Assert.Equal(ImportColor.Linear, project.Database.SettingsOf(made).Color);
        Assert.Contains("can't be packed", project.Making.WhyNotPacked([made]), StringComparison.Ordinal);

        Landed(editor);
        Assert.Null(editor.Textures.ProblemOf(made));
        Assert.Equal((8u, 8u), editor.Textures.Imported(made)?.Made is { } import ? (import.Width, import.Height) : default);
        Assert.InRange(Shown(editor, made, PreviewChannel.Green), 96, 104);
        Assert.InRange(Shown(editor, made, PreviewChannel.Blue), 250, 255);
    }

    /// <summary>
    /// A packed texture's tile is a picture of what its channels make, as an image's is of the image -
    /// roughness in green and metalness in blue, red and alpha their numbers - made again once an
    /// image it reads changes and it is imported again.
    /// </summary>
    [Fact]
    public void APackedTexturesTileIsAPictureOfWhatItsChannelsMake()
    {
        Maps();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;
        Landed(editor);
        project.OpenFolder(project.FolderAt("assets/textures")!);
        Assert.True(project.Making.PackTextures([Metallic, Roughness])?.Done);
        Landed(editor);

        ProjectItemViewModel Tile() => project.Entries.Single(entry => entry.Path == "assets/textures/Road_MetallicRoughness.texture");
        Thumbnail Picture()
        {
            project.ThumbnailOf(Tile());
            project.Thumbnails.Finish();
            return Assert.IsType<Thumbnail>(project.ThumbnailOf(Tile()));
        }

        Thumbnail picture = Picture();
        Assert.Equal((8, 8), (picture.Width, picture.Height));
        Assert.Equal([255, 100, 255, 255], picture.Pixels[..4]);

        string roughness = Path.Combine(Assets, Roughness);
        File.WriteAllBytes(roughness, Gray(8, 200));
        File.SetLastWriteTimeUtc(roughness, DateTime.UtcNow.AddMinutes(1));
        editor.Textures.Sync();
        Landed(editor);
        Assert.Equal([255, 200, 255, 255], Picture().Pixels[..4]);
    }

    /// <summary>
    /// A packed texture is imported again as an image it reads changes, though its own file does not;
    /// an image moved is still read, found by its identity; and one gone is said, by its name.
    /// </summary>
    [Fact]
    public void APackedTextureIsImportedAgainAsAnImageItReadsChanges()
    {
        Maps();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;
        Landed(editor);
        project.OpenFolder(project.FolderAt("assets/textures")!);
        Assert.True(project.Making.PackTextures([Roughness, Metallic])?.Done);
        const string made = "textures/Road_MetallicRoughness.texture";
        Landed(editor);
        Assert.InRange(Shown(editor, made, PreviewChannel.Green), 96, 104);
        int version = editor.Textures.VersionOf(made);

        // Synced untouched: current, as it was.
        editor.Textures.Sync();
        Landed(editor);
        Assert.Equal(version, editor.Textures.VersionOf(made));

        string roughness = Path.Combine(Assets, Roughness);
        File.WriteAllBytes(roughness, Gray(8, 200));
        File.SetLastWriteTimeUtc(roughness, DateTime.UtcNow.AddMinutes(1));
        editor.Textures.Sync();
        Landed(editor);
        Assert.NotEqual(version, editor.Textures.VersionOf(made));
        Assert.InRange(Shown(editor, made, PreviewChannel.Green), 196, 204);

        // Moved with its sidecar: found by its identity, where the packed texture's file still says the
        // path it had.
        string moved = Path.Combine(Assets, "Roughness.png");
        File.Move(roughness, moved);
        File.Move(roughness + ".abyss", moved + ".abyss");
        project.Database.Refresh();
        Assert.Equal(Path.GetFullPath(moved), Path.GetFullPath(Assert.IsType<string>(editor.Textures.PackedOf(made)?[1].File)));
        Assert.Equal(Roughness, PackedTextureFile.Read(File.ReadAllText(Path.Combine(Assets, made)))?.Green.Texture);

        File.Delete(Path.Combine(Assets, Metallic));
        File.Delete(Path.Combine(Assets, Metallic) + ".abyss");
        project.Database.Refresh();
        editor.Textures.Sync();
        Landed(editor);
        Assert.Contains("Road_Metallic", editor.Textures.ProblemOf(made), StringComparison.Ordinal);
    }

    /// <summary>
    /// A packed texture's channels are shown where it is inspected, named for what reads them: an image
    /// a channel reads picked, not itself nor one made on import; held until Apply, which writes them
    /// to its file and imports it again, and Revert puts back what the file says.
    /// </summary>
    [Fact]
    public void APackedTexturesChannelsAreWrittenAndImportedAgain()
    {
        Maps();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/textures")!);
        Assert.True(project.Making.NewPackedTexture()?.Done);
        const string made = "textures/NewPackedTexture.texture";
        Landed(editor);

        ImportViewModel import = Inspector(editor, made);
        PackedTextureViewModel packed = Assert.IsType<PackedTextureViewModel>(import.Packed);
        Assert.Null(packed.Problem);
        Assert.Equal(("Red", "Green (Roughness)", "Blue (Metallic)"), (packed.LabelOf(0), packed.LabelOf(1), packed.LabelOf(2)));
        packed.Layout = PackedTextureLayout.Orm;
        Assert.Equal("Red (Occlusion)", packed.LabelOf(0));

        Assert.False(packed.Pick(1, made));
        Assert.True(packed.Pick(1, Roughness));
        Assert.Equal(Roughness, packed.TextureOf(1));
        Assert.True(import.Changed);
        import.Revert.Execute();
        Assert.Null(packed.TextureOf(1));
        Assert.Equal(PackedTextureLayout.MetallicRoughness, packed.Layout);
        Assert.False(import.Changed);

        int version = editor.Textures.VersionOf(made);
        Assert.True(packed.Pick(1, Roughness));
        packed.SetInvert(1, true);
        packed.SetValue(2, 0.25f);
        packed.SetValue(3, 7f);
        Assert.Equal(1f, packed.ChannelAt(3).Value);
        Assert.True(import.Save());
        PackedTextureFile written = Assert.IsType<PackedTextureFile>(PackedTextureFile.Read(File.ReadAllText(Path.Combine(Assets, made))));
        Assert.Equal((Roughness, true, 0.25f), (written.Green.Texture, written.Green.Invert, written.Blue.Value));

        Landed(editor);
        Assert.NotEqual(version, editor.Textures.VersionOf(made));
        Assert.Null(editor.Textures.ProblemOf(made));
        Assert.Equal((8u, 8u), editor.Textures.Imported(made)?.Made is { } import2 ? (import2.Width, import2.Height) : default);
        Assert.InRange(Shown(editor, made, PreviewChannel.Green), 151, 159);
        Assert.InRange(Shown(editor, made, PreviewChannel.Blue), 60, 68);
    }

    /// <summary>A gray PNG <paramref name="size"/> texels square, every one <paramref name="value"/>.</summary>
    internal static byte[] Gray(int size, byte value)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            for (int x = 0; x < size; x++)
            {
                raw.WriteByte(value);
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
        BinaryPrimitives.WriteInt32BigEndian(header, size);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), size);
        header[8] = 8;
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

        Span<byte> check = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(check, crc ^ 0xFFFFFFFFu);
        png.Write(check);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
