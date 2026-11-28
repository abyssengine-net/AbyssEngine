using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A project's textures imported into its cache in the background: the cache made beside its
/// folders and left out of version control, each texture imported once and again only when it or
/// its settings change, the world told of each as it lands, and the inspector showing what it
/// made and a preview of it.
/// </summary>
public sealed class TextureImportTests : IDisposable
{
    private const string Checker = "textures/checker.png";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-texture-imports-{Guid.NewGuid():N}");

    public TextureImportTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets", "textures"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Source);
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Source => Path.Combine(Assets, "textures", "checker.png");

    private string Cache => Path.Combine(_game, TextureCache.FolderName);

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

    private ImportViewModel Inspector(EditorViewModel editor)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("assets/textures")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "assets/" + Checker);
        return Assert.IsType<ImportViewModel>(project.Inspected);
    }

    /// <summary>
    /// A project opened imports its textures into a cache beside its folders, which keeps itself
    /// out of version control and is not one of the Project panel's folders; while one imports the
    /// status bar says so, and once it lands the world reads it at once.
    /// </summary>
    [Fact]
    public void AProjectOpenedImportsItsTexturesIntoItsCache()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);

        Assert.True(editor.Textures.Busy);
        Assert.True(editor.Textures.IsImporting(Checker));
        Assert.Equal("Importing 1 of 1 · checker.png", editor.Textures.Status);

        Landed(editor);

        Assert.False(editor.Textures.Busy);
        Assert.Null(editor.Textures.Status);
        Assert.Equal("# The editor's, made again whenever it is deleted.\n*\n", File.ReadAllText(Path.Combine(Cache, ".gitignore")));
        Assert.True(File.Exists(Path.Combine(Cache, TextureCache.ManifestName)));
        Assert.DoesNotContain(editor.Project.TopPaths, top => top.EndsWith(TextureCache.FolderName, StringComparison.OrdinalIgnoreCase));

        CachedTexture held = Assert.IsType<CachedTexture>(editor.Textures.Imported(Checker));
        Assert.Equal(Checker, held.Source);
        Assert.Equal((64u, 64u, 7u), (held.Made.Width, held.Made.Height, held.Made.Levels));
        Assert.Equal(ImportedFormat.Bc1Srgb, held.Made.Format);
        Assert.Equal(TextureImporter.Version, held.Importer);

        string artifact = Assert.IsType<string>(editor.Textures.ArtifactOf(Checker));
        Assert.StartsWith(Path.Combine(Cache, "textures"), artifact, StringComparison.Ordinal);
        Assert.EndsWith(editor.Project.Database.IdOf(Checker) + ".ktx2", artifact, StringComparison.Ordinal);

        ImageId image = world.LoadImage(Checker);
        Assert.Equal(AssetState.Loaded, world.StateOf(image));
    }

    /// <summary>
    /// A texture current in the cache is not imported again when the project is opened again, and
    /// the world is told of it at once; one changed on the disk is, and one only touched is not.
    /// </summary>
    [Fact]
    public void OnlyATextureThatChangedIsImportedAgain()
    {
        using (World first = Project())
        {
            Landed(Editor(first, Assets));
        }

        string artifact = Directory.GetFiles(Path.Combine(Cache, "textures"), "*.ktx2", SearchOption.AllDirectories).Single();
        DateTime written = File.GetLastWriteTimeUtc(artifact);

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Assert.False(editor.Textures.Busy, "current, so nothing to import");
        Assert.Equal(AssetState.Loaded, world.StateOf(world.LoadImage(Checker)));

        // Touched, and not changed: its hash says so, and nothing is imported.
        File.SetLastWriteTimeUtc(Source, DateTime.UtcNow.AddMinutes(1));
        editor.Textures.Sync();
        Assert.True(editor.Textures.Busy, "its time differs, so its hash is asked");
        Landed(editor);
        Assert.Equal(written, File.GetLastWriteTimeUtc(artifact));
        editor.Textures.Sync();
        Assert.False(editor.Textures.Busy, "and recorded as it is now");

        // Changed: imported again.
        File.Copy(Path.Combine(AppContext.BaseDirectory, "assets", "textures", "checker.png"), Path.Combine(Assets, "textures", "other.png"));
        byte[] bytes = File.ReadAllBytes(Source);
        bytes[^20] ^= 0;
        File.WriteAllBytes(Source, [.. bytes, .. "x"u8]);
        editor.Textures.Sync();
        Assert.True(editor.Textures.IsImporting(Checker));
        string hash = editor.Textures.Imported(Checker)!.Hash;
        Landed(editor);
        Assert.NotEqual(hash, editor.Textures.Imported(Checker)!.Hash);
    }

    /// <summary>
    /// The inspector shows a texture's import: its format and size, a preview of a mipmap and a
    /// channel, and what it is in words; Apply imports a change of its pixels again - its size, its
    /// compression - and draws a change of its filter anew without importing.
    /// </summary>
    [Fact]
    public void TheInspectorShowsTheImportAndAppliesASettingToIt()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);
        import.Poll();

        Assert.Equal("BC1 sRGB · 64 × 64 · 2.7 KB", import.Format);
        Assert.Equal("64 × 64 from 64 × 64 · BC1 sRGB · 7 mipmaps · 2.7 KB · showing mip 0: 64 × 64", import.PreviewInfo);
        TexturePreview preview = Assert.IsType<TexturePreview>(import.Preview);
        Assert.Equal((256u, 256u), (preview.Width, preview.Height)); // Each texel four pixels square.

        int version = import.PreviewVersion;
        import.PreviewLevel = 2;
        Assert.NotEqual(version, import.PreviewVersion);
        Assert.Equal((256u, 256u), (import.Preview!.Width, import.Preview.Height)); // 16 by 16, each texel 16 pixels square.
        Assert.EndsWith("showing mip 2: 16 × 16", import.PreviewInfo, StringComparison.Ordinal);
        import.PreviewChannel = PreviewChannel.Red;
        Assert.True(import.Preview.Pixels.Chunk(4).All(pixel => pixel[0] == pixel[1] && pixel[1] == pixel[2] && pixel[3] == 255), "red as gray");
        import.PreviewLevel = 40;
        Assert.Equal(6u, import.PreviewLevel); // No further than its last.

        // A change of its pixels imports it again.
        import.MaxSize = 32;
        Assert.True(import.Changed);
        Assert.True(import.Save());
        Assert.True(import.Importing);
        Assert.Empty(import.Note);
        Assert.Equal(32u, editor.Project.Database.SettingsOf(Checker).MaxSize);
        Landed(editor);
        import.Poll();
        Assert.False(import.Importing);
        Assert.Equal((32u, 6u), (import.Imported!.Made.Width, import.Imported.Made.Levels));
        Assert.Equal(5u, import.PreviewLevel); // Kept within the levels it has now.

        // A change of how it is filtered only draws it anew.
        import.Filter = ImportFilter.Point;
        Assert.True(import.Save());
        Assert.False(import.Importing);
        Assert.Empty(import.Note);

        // A compression is a change of its pixels: high quality is BC7, none the texels as they were.
        import.Compression = ImportCompression.HighQuality;
        Assert.True(import.Save());
        Assert.True(import.Importing);
        Landed(editor);
        import.Poll();
        Assert.StartsWith("BC7 sRGB · 32 × 32", import.Format, StringComparison.Ordinal);
        import.Compression = ImportCompression.Uncompressed;
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();
        Assert.StartsWith("RGBA8 sRGB · 32 × 32", import.Format, StringComparison.Ordinal);
    }

    /// <summary>
    /// Settings applied again while an import of the texture is under way are imported after it,
    /// and the later import is the one recorded and drawn, whichever lands last.
    /// </summary>
    [Fact]
    public void ALaterApplyOutranksAnImportStillUnderWay()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        AssetDatabase database = editor.Project.Database;

        var sharper = new ImportSettings(default, default, default, default, MipFilter: ImportMipFilter.Kaiser);
        Assert.True(database.Set(Checker, sharper));
        editor.Textures.Applied(Checker, sharper);
        editor.Textures.Finish();

        // Landed, and not yet taken, when it is asked for again.
        var smaller = new ImportSettings(default, default, default, default, MaxSize: 32);
        Assert.True(database.Set(Checker, smaller));
        editor.Textures.Applied(Checker, smaller);
        Landed(editor);

        Assert.False(editor.Textures.Busy);
        Assert.Equal(32u, editor.Textures.Imported(Checker)!.Made.Width);
        Assert.Equal(smaller.PixelSettings(), editor.Textures.Imported(Checker)!.Pixels);
    }

    /// <summary>The defaults a texture nobody configured shows, and a sidecar that holds only what was chosen.</summary>
    [Fact]
    public void ATextureShowsTheDefaultsAndWritesOnlyWhatWasChosen()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ImportViewModel import = Inspector(editor);

        Assert.True(import.Srgb);
        Assert.True(import.GenerateMipmaps);
        Assert.Equal(ImportMipFilter.Box, import.MipFilter);
        Assert.Equal(ImportFilter.Bilinear, import.FilterShown);
        Assert.Equal(ImportWrap.Repeat, import.WrapShown);
        Assert.Equal(2048u, import.MaxSize);
        Assert.Equal(1, import.Aniso);
        Assert.Equal(ImportCompression.NormalQuality, import.Compression);
        Assert.False(import.Changed);

        import.MaxSize = 2048;
        import.MipFilter = ImportMipFilter.Box;
        import.Aniso = 1;
        import.Compression = ImportCompression.NormalQuality;
        Assert.False(import.Changed, "the defaults chosen are nothing said");

        import.GenerateMipmaps = false;
        import.MipFilter = ImportMipFilter.Kaiser;
        import.Aniso = 30;
        import.Compression = ImportCompression.HighQuality;
        Assert.Equal(16, import.Aniso);
        Assert.Throws<ArgumentOutOfRangeException>(() => import.MaxSize = 1000);
        Assert.Equal(new ImportSettings(ImportAxes.AsFile, ImportColor.AsFormat, ImportFilter.Default, ImportWrap.Default, ImportMipmaps.Off, ImportMipFilter.Kaiser, 0, 16, Compression: ImportCompression.HighQuality), import.Wanted);

        import.Restore();
        Assert.False(import.Changed);
        Assert.True(import.GenerateMipmaps);
    }

    /// <summary>
    /// A texture's type picked takes the settings that type starts with: a sprite has no mipmaps and
    /// clamps, anything else has them and tiles; a normal map and a single channel have no sRGB to
    /// set, and a single channel is compressed as one channel, BC4.
    /// </summary>
    [Fact]
    public void ATexturesTypeTakesTheSettingsItStartsWith()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);

        Assert.Equal(ImportTextureType.Default, import.TextureType);
        Assert.True(import.ShowsSrgb);

        import.TextureType = ImportTextureType.Sprite;
        Assert.False(import.GenerateMipmaps);
        Assert.Equal(ImportWrap.Clamp, import.WrapShown);
        Assert.True(import.ShowsSrgb);
        Assert.True(import.Changed);

        import.TextureType = ImportTextureType.NormalMap;
        Assert.True(import.GenerateMipmaps);
        Assert.Equal(ImportWrap.Repeat, import.WrapShown);
        Assert.False(import.ShowsSrgb);
        Assert.False(import.Srgb, "a normal map's numbers are never color");

        import.TextureType = ImportTextureType.SingleChannel;
        Assert.True(import.Save());
        Assert.True(import.Importing);
        Landed(editor);
        import.Poll();

        Assert.Equal(ImportTextureType.SingleChannel, editor.Project.Database.SettingsOf(Checker).TextureType);
        Assert.Equal(ImportedFormat.Bc4, import.Imported!.Made.Format);
        Assert.StartsWith("BC4 linear · 64 × 64", import.Format, StringComparison.Ordinal);
    }

    /// <summary>
    /// Texture Shape is a Default or a Single Channel texture's. Set to 3D, an image whose size holds a
    /// cube of square slices takes that grid, the checker's four by four slices of 16; it imports sixteen
    /// slices deep, which the preview shows whole, a cube turned as asked, or a slice at a time; the
    /// project offers it where a 3D texture is taken and nowhere a flat image is; and another Texture
    /// Type puts it back to 2D.
    /// </summary>
    [Fact]
    public void AnImageIsImportedAsA3DTexture()
    {
        Assert.Equal((16u, 8u), ImportViewModel.CubeGrid(2048, 1024));
        Assert.Equal((4u, 4u), ImportViewModel.CubeGrid(64, 64));
        Assert.Null(ImportViewModel.CubeGrid(1024, 1024));

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);

        Assert.True(import.ShowsShape);
        import.Shape = ImportShape.Volume;
        Assert.True(import.IsVolume);
        Assert.Equal((4u, 4u), (import.Columns, import.Rows));
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();

        Assert.Equal(ImportShape.Volume, editor.Project.Database.SettingsOf(Checker).Shape);
        Assert.Null(import.Problem);
        Assert.Equal("RGBA8 sRGB · 16 × 16 × 16 · 16 KB", import.Format);
        Assert.Equal(16u, import.PreviewDepth);
        Assert.False(import.PreviewsSlices);
        Assert.Contains("showing all of it", import.PreviewInfo, StringComparison.Ordinal);
        Assert.Equal((ImportViewModel.PreviewSize, ImportViewModel.PreviewSize), (import.Preview?.Width, import.Preview?.Height));
        int version = import.PreviewVersion;
        import.TurnPreview(400f, 200f);
        Assert.Equal((ImportViewModel.DefaultYaw + 40f, 89f), (import.PreviewYaw, import.PreviewPitch));
        Assert.NotEqual(version, import.PreviewVersion);

        import.PreviewsSlices = true;
        import.PreviewSlice = 40;
        Assert.Equal(15u, import.PreviewSlice);
        Assert.Contains("showing slice 15", import.PreviewInfo, StringComparison.Ordinal);
        Assert.Equal([Checker], editor.Project.Volumes);
        Assert.DoesNotContain(Checker, editor.Project.FlatImages);

        import.TextureType = ImportTextureType.NormalMap;
        Assert.False(import.ShowsShape);
        Assert.Equal(ImportShape.Flat, import.Shape);
    }

    /// <summary>
    /// Settings applied while the texture's import is still under way are imported after it, never beside it, so
    /// the import left in the cache is the one they say: here a 3D texture's, neither compressed nor given mipmaps,
    /// after a picture's, both, which takes far longer.
    /// </summary>
    [Fact]
    public void SettingsAppliedDuringAnImportAreImportedAfterIt()
    {
        const string smoke = "textures/smoke.hdr";
        File.WriteAllBytes(Path.Combine(Assets, smoke), PackBuilderTests.Hdr(1024, 512));
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Assert.True(editor.Textures.IsImporting(smoke), "as a picture, as the project opens");

        AssetDatabase database = editor.Project.Database;
        Assert.True(database.Set(smoke, database.SettingsOf(smoke) with { Shape = ImportShape.Volume, Columns = 16, Rows = 8 }));
        editor.Textures.Applied(smoke, database.SettingsFor(smoke, TexturePlatform.Desktop));
        Landed(editor);

        string artifact = Assert.IsType<string>(editor.Textures.ArtifactOf(smoke));
        Assert.Equal(128u, editor.Textures.Imported(smoke)?.Made.Depth);
        Assert.Equal(64u, TextureImporter.Preview(artifact, 0, 127, PreviewChannel.Rgb, 64).Width);
    }

    /// <summary>
    /// A cubemap keeps its mipmaps and its sRGB, which an 8-bit sky's color needs, and names the
    /// layout its shape is read as; a square image is no cubemap's shape, and its inspector says so.
    /// </summary>
    [Fact]
    public void ACubemapSaysTheLayoutItsShapeIsReadAs()
    {
        Assert.Equal("Panorama, 4096 × 2048", ImportViewModel.LayoutOf(4096, 2048));
        Assert.Equal("Cross, 4096 × 3072", ImportViewModel.LayoutOf(4096, 3072));
        Assert.Equal("Cross, 3072 × 4096", ImportViewModel.LayoutOf(3072, 4096));
        Assert.Equal("Strip, 6144 × 1024", ImportViewModel.LayoutOf(6144, 1024));
        Assert.Equal("Strip, 1024 × 6144", ImportViewModel.LayoutOf(1024, 6144));
        Assert.Equal("Not a cubemap's shape, 64 × 64", ImportViewModel.LayoutOf(64, 64));

        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);
        ImportViewModel import = Inspector(editor);

        import.TextureType = ImportTextureType.Cubemap;
        Assert.True(import.IsCubemap);
        Assert.True(import.GenerateMipmaps);
        Assert.True(import.ShowsSrgb);
        Assert.True(import.Save());
        Landed(editor);
        import.Poll();

        Assert.Equal(ImportTextureType.Cubemap, editor.Project.Database.SettingsOf(Checker).TextureType);
        Assert.Contains("64 by 64", import.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// A cubemap's import holds the light its sky gives beside it; one without it, as an import made
    /// before the importer wrote it is, is imported again as the project opens, and a texture of
    /// another type, whole, is not.
    /// </summary>
    [Fact]
    public void ACubemapWithoutItsLightIsImportedAgain()
    {
        const string sky = "textures/sky.hdr";
        File.WriteAllBytes(Path.Combine(Assets, sky), PackBuilderTests.Hdr(16, 8));
        AssetDatabase database = AssetDatabase.Open(Assets);
        Assert.True(database.Set(sky, database.SettingsOf(sky) with { TextureType = ImportTextureType.Cubemap }));
        string[] lights;
        using (World first = Project())
        {
            EditorViewModel editor = Editor(first, Assets);
            Landed(editor);
            lights = [.. TextureImporter.LightMapsOf(Assert.IsType<string>(editor.Textures.ArtifactOf(sky)))];
            Assert.All(lights, light => Assert.True(File.Exists(light), light));
        }

        File.Delete(lights[0]);
        using World world = Project();
        EditorViewModel again = Editor(world, Assets);
        Assert.True(again.Textures.IsImporting(sky), "without its light, imported again");
        Assert.False(again.Textures.IsImporting(Checker), "whole, so not");
        Landed(again);
        Assert.All(lights, light => Assert.True(File.Exists(light), light));
    }

    /// <summary>A texture that cannot be imported says why, in its inspector and in the log, and its source is drawn.</summary>
    [Fact]
    public void ATextureThatCannotBeImportedSaysWhy()
    {
        File.WriteAllText(Source, "not a picture");
        LogReader reader = LogReader.FromNow();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        string problem = Assert.IsType<string>(editor.Textures.ProblemOf(Checker));
        Assert.Contains("could not be imported", problem, StringComparison.Ordinal);
        Assert.Null(editor.Textures.Imported(Checker));
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "texture" && entry.Message.Contains("checker.png could not be imported, so its source is drawn", StringComparison.Ordinal));

        ImportViewModel import = Inspector(editor);
        import.Poll();
        Assert.Equal(problem, import.Problem);
        Assert.Equal("not imported yet", import.Format);
        Assert.Null(import.Preview);
    }

    /// <summary>
    /// The cache's record survives the editor: written, read back as it was; one from another
    /// build, or one that cannot be read, is no record, and every texture is imported again.
    /// </summary>
    [Fact]
    public void TheCachesRecordIsReadBackAsItWasWritten()
    {
        var cache = new TextureCache();
        Assert.True(cache.Open(_game));
        var id = new AssetGuid(Guid.NewGuid());
        var made = new ImportedTexture(32, 16, 6, ImportedFormat.Rgba8, 2728, 64, 32);
        var settings = new ImportSettings(default, ImportColor.Linear, default, default, MaxSize: 32, Compression: ImportCompression.HighQuality);
        var entry = new CachedTexture(Checker, 1234, new DateTime(2026, 10, 2, 5, 0, 0, DateTimeKind.Utc), "ab12", settings.PixelSettings(), TextureImporter.Version, made);
        cache.Record(id, entry);

        var again = new TextureCache();
        Assert.True(again.Open(_game));
        Assert.Equal(entry, again.Of(id));
        Assert.False(again.Holds(id, "ab12", settings), "no import on the disk for it");

        File.WriteAllText(Path.Combine(Cache, TextureCache.ManifestName), "{ nope");
        var broken = new TextureCache();
        Assert.True(broken.Open(_game));
        Assert.Equal(0, broken.Count);
        Assert.Contains("could not be read", broken.Problem, StringComparison.Ordinal);

        Assert.False(new TextureCache().Open(string.Empty), "no project, no cache");
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
