using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Noise textures: a file the editor writes as the engine reads it; made by the Create menu, one
/// channel, in the assets alone; its settings edited where it is inspected, held in their ranges,
/// written to its file and imported again; and 3D as its Texture Shape says, as deep as it says.
/// </summary>
public sealed class NoiseTextureTests : IDisposable
{
    private const string Clouds = "textures/clouds.noise";

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-noise-textures-{Guid.NewGuid():N}");

    public NoiseTextureTests()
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

    /// <summary>
    /// Every kind and fractal the editor writes is a file the engine imports; a file is read back as
    /// it was written, what it does not say as a new one says, and one of another version is none.
    /// </summary>
    [Fact]
    public void ANoiseFileIsWrittenAsTheEngineReadsIt()
    {
        var single = new ImportSettings(default, default, default, default, TextureType: ImportTextureType.SingleChannel, Compression: ImportCompression.Uncompressed);
        foreach (NoiseTextureKind kind in Enum.GetValues<NoiseTextureKind>())
        {
            foreach (NoiseTextureFractal fractal in Enum.GetValues<NoiseTextureFractal>())
            {
                var noise = new NoiseFile { Kind = kind, Fractal = fractal, Width = 16, Height = 8, Frequency = 2, Gain = 0.25f, BlackPoint = 0.125f, Invert = true };
                Assert.Equal(noise, NoiseFile.Read(noise.ToJson()));

                string file = Path.Combine(_game, $"{kind}-{fractal}{NoiseFile.Extension}");
                File.WriteAllText(file, noise.ToJson());
                ImportedTexture made = TextureImporter.Import(file, single, Path.Combine(_game, $"{kind}-{fractal}.ktx2"));
                Assert.Equal((16u, 8u, ImportedFormat.R8), (made.Width, made.Height, made.Format));
            }
        }

        Assert.Contains("\"kind\": \"perlinCellular\"", new NoiseFile { Kind = NoiseTextureKind.PerlinCellular }.ToJson(), StringComparison.Ordinal);
        Assert.Contains("\"kind\": \"curl\"", new NoiseFile { Kind = NoiseTextureKind.Curl }.ToJson(), StringComparison.Ordinal);
        Assert.Equal(new NoiseFile(), NoiseFile.Read("""{ "abyssNoise": 1 }"""));
        Assert.Equal(new NoiseFile(), NoiseFile.Read(NoiseFile.New));
        Assert.Null(NoiseFile.Read("""{ "abyssNoise": 2 }"""));
        Assert.Null(NoiseFile.Read("[ 1 ]"));
    }

    /// <summary>
    /// The Create menu's Noise Texture makes a new noise texture in the open folder of the assets,
    /// imported as one channel, which its texels are, and imported at once at its size; it is made
    /// nowhere else.
    /// </summary>
    [Fact]
    public void TheCreateMenuMakesANoiseTextureOfOneChannel()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ProjectViewModel project = editor.Project;

        project.OpenFolder(project.FolderAt("scripts")!);
        Assert.NotNull(project.Making.WhyNoNoise);
        Assert.Null(project.Making.NewNoise());

        project.OpenFolder(project.FolderAt("assets/textures")!);
        Assert.Null(project.Making.WhyNoNoise);
        Assert.True(project.Making.NewNoise()?.Done);

        const string made = "textures/NewNoise.noise";
        Assert.Equal(NoiseFile.New, File.ReadAllText(Path.Combine(Assets, made)));
        Assert.Equal(ImportTextureType.SingleChannel, project.Database.SettingsOf(made).TextureType);
        Landed(editor);
        Assert.Equal((256u, 256u, 1u, ImportedFormat.Bc4), editor.Textures.Imported(made)?.Made is { } import ? (import.Width, import.Height, import.Depth, import.Format) : default);
    }

    /// <summary>
    /// A noise texture's own settings are shown where it is inspected: each held within its range,
    /// black at or below white, and held until Apply, as its import settings are, which writes them to
    /// its file and imports it again; Revert puts back what the file says. Made 3D, it is no larger
    /// than a 3D one may be, takes no grid, and is imported as deep as it says.
    /// </summary>
    [Fact]
    public void ANoiseTexturesSettingsAreWrittenAndImportedAgain()
    {
        string file = Path.Combine(Assets, Clouds);
        File.WriteAllText(file, new NoiseFile { Width = 64, Height = 64, Depth = 16 }.ToJson());
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        ImportViewModel import = Inspector(editor, Clouds);
        NoiseViewModel noise = Assert.IsType<NoiseViewModel>(import.Noise);
        Assert.Equal((64u, 64u), (noise.Width, noise.Height));
        Assert.Null(noise.Problem);
        int version = editor.Textures.VersionOf(Clouds);

        string written = File.ReadAllText(file);
        noise.Frequency = 1000;
        noise.Kind = NoiseTextureKind.Cellular;
        Assert.Equal((NoiseFile.MostFrequency, NoiseTextureKind.Cellular), (noise.Frequency, noise.Kind));
        Assert.Equal(written, File.ReadAllText(file));
        Assert.True(import.Changed);
        import.Revert.Execute();
        Assert.Equal((4u, NoiseTextureKind.Perlin), (noise.Frequency, noise.Kind));
        Assert.False(import.Changed);

        noise.Frequency = 1000;
        noise.Kind = NoiseTextureKind.Cellular;
        noise.BlackPoint = 0.8f;
        Assert.Equal((0.8f, 1f), (noise.BlackPoint, noise.WhitePoint));
        noise.WhitePoint = 0.5f;
        Assert.Equal((0.5f, 0.5f), (noise.BlackPoint, noise.WhitePoint));
        noise.Fractal = NoiseTextureFractal.None;
        Assert.False(noise.HasOctaves);
        Assert.True(noise.IsShaped);
        ImportTextureType kept = import.TextureType;
        import.TextureType = ImportTextureType.SingleChannel;
        import.SetNoiseKind(NoiseTextureKind.Curl);
        Assert.Equal(NoiseTextureKind.Curl, noise.Kind);
        Assert.Equal(ImportTextureType.Default, import.TextureType);
        Assert.False(noise.IsShaped, "Curl noise's ways are not shaped by its black and white points or Invert");
        import.SetNoiseKind(NoiseTextureKind.Cellular);
        import.TextureType = kept;

        // Applied: its file written, and imported again.
        Assert.True(import.Save());
        Assert.Equal((NoiseFile.MostFrequency, NoiseTextureKind.Cellular, 0.5f), NoiseFile.Read(File.ReadAllText(file)) is { } read ? (read.Frequency, read.Kind, read.BlackPoint) : default);
        Landed(editor);
        Assert.NotEqual(version, editor.Textures.VersionOf(Clouds));
        Assert.Null(editor.Textures.ProblemOf(Clouds));

        noise.Width = 1000;
        Assert.Equal(1000u, noise.Width);
        import.Shape = ImportShape.Volume;
        Assert.Equal((NoiseFile.MostVolumeSide, 64u), (noise.Width, noise.Height));
        Assert.Equal((0u, 0u), (import.Wanted.Columns, import.Wanted.Rows));
        Assert.True(import.Save());
        Landed(editor);
        Assert.Equal((NoiseFile.MostVolumeSide, 64u, 16u), editor.Textures.Imported(Clouds)?.Made is { } made ? (made.Width, made.Height, made.Depth) : default);
    }

    /// <summary>A file that is no noise file is shown as one of the defaults, saying why.</summary>
    [Fact]
    public void ANoiseFileThatCannotBeReadSaysWhy()
    {
        File.WriteAllText(Path.Combine(Assets, Clouds), "not a noise");
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Landed(editor);

        NoiseViewModel noise = Assert.IsType<NoiseViewModel>(Inspector(editor, Clouds).Noise);
        Assert.Contains("no noise file", noise.Problem, StringComparison.Ordinal);
        Assert.Equal(new NoiseFile(), noise.Noise);
        Assert.NotNull(editor.Textures.ProblemOf(Clouds));
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
