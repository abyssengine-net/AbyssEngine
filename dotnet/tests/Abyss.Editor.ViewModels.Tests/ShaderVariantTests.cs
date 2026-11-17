using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The variants drawing asks the game's shaders for: written into the game's list of them as they
/// are drawn, compiled to SPIR-V into the project's cache in the background and again only when what
/// they are made of changes, a mistake said and what compiled before kept, forgotten on Clear, and
/// listed by a shader's inspector a row each with only what makes it another program.
/// </summary>
/// <remarks>
/// The worlds here have no renderer, so nothing is drawn in them: a test says what was drawn
/// (<see cref="ShaderVariants.Drew"/>), as the world would have, and everything after is real.
/// </remarks>
public sealed class ShaderVariantTests : IDisposable
{
    private const string Plain = "plain.wgsl";
    private const string Warm = "MATERIAL_BIND_GROUP=3u WARM";
    private const string Cold = "MATERIAL_BIND_GROUP=3u";

    private const string PlainText = """
        struct Params {
            color: vec4<f32>, // = 1, 0, 0, 1
        }

        @group(constants::MATERIAL_BIND_GROUP) @binding(0) var<uniform> params: Params;

        @fragment
        fn fragment() -> @location(0) vec4<f32> {
            @if(WARM) {
                return params.color * 2.0;
            } @else {
                return params.color;
            }
        }
        """;

    private readonly string _game = Path.Combine(Path.GetTempPath(), $"abyss-shader-variants-{Guid.NewGuid():N}");

    public ShaderVariantTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "assets"));
        Directory.CreateDirectory(Path.Combine(_game, "scripts"));
        Directory.CreateDirectory(Path.Combine(_game, "shaders"));
        File.WriteAllText(Shader, PlainText);
    }

    private string Assets => Path.Combine(_game, "assets");

    private string Shader => Path.Combine(_game, "shaders", Plain);

    private string Cache => Path.Combine(_game, TextureCache.FolderName);

    private string List => ShaderVariantList.FileIn(_game);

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
        editor.Project.ShadersFolder = "shaders";
        editor.Project.Scan(assets, AssetDatabase.Open(assets), ["scripts", "shaders"]);
        return editor;
    }

    /// <summary>Says the world drew <paramref name="switches"/> of the shader, and takes it.</summary>
    private static void Draw(EditorViewModel editor, params string[] switches)
    {
        editor.Variants.Drew([.. switches.Select(each => new DrawnVariant(Plain, each))]);
        editor.Show();
    }

    /// <summary>Lets the compile under way land, and takes it.</summary>
    private static void Landed(EditorViewModel editor)
    {
        editor.Variants.Finish();
        editor.Show();
    }

    private static string Artifact(EditorViewModel editor, string switches) => editor.Variants.Cache.ArtifactOf(Plain, switches);

    /// <summary>
    /// A variant drawn is kept in the cache beside the textures and compiled in the background: the
    /// status bar says so meanwhile, and it lands as a SPIR-V file under the cache, with what it was
    /// compiled from and how big it is — and said in the log.
    /// </summary>
    [Fact]
    public void AVariantDrawnIsCompiledIntoTheCache()
    {
        LogReader reader = LogReader.FromNow();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Assert.Equal(Cache, editor.Variants.Cache.Root);

        Draw(editor, Warm);

        Assert.True(editor.Variants.Busy);
        Assert.True(editor.Variants.IsCompiling(Plain));
        Assert.Equal("Compiling shaders 1 of 1 · plain.wgsl", editor.Variants.Status);

        Landed(editor);

        Assert.False(editor.Variants.Busy);
        Assert.Null(editor.Variants.Status);
        Assert.Null(editor.Variants.ProblemOf(Plain));

        CachedVariant held = Assert.Single(editor.Variants.Cache.Of(Plain));
        Assert.Equal(Warm, held.Switches);
        Assert.True(held.Compiled);
        using (ShaderCompiler compiler = world.ShaderCompiler())
        {
            Assert.Equal(compiler.Stamp(Plain), held.Stamp);
        }

        string artifact = Artifact(editor, Warm);
        Assert.StartsWith(Path.Combine(Cache, "shaders"), artifact, StringComparison.Ordinal);
        Assert.EndsWith(".spv", artifact, StringComparison.Ordinal);
        Assert.Equal(new FileInfo(artifact).Length, held.Made.Bytes);
        Assert.InRange(held.Made.Packed, 1u, held.Made.Bytes - 1);
        Assert.True(File.Exists(Path.Combine(Cache, VariantCache.ManifestName)));

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "shader" && entry.Message.StartsWith("plain.wgsl: 1 variant compiled in", StringComparison.Ordinal) && entry.Message.Contains("packed", StringComparison.Ordinal));
    }

    /// <summary>
    /// A shader drawn again in another session is looked at and not compiled again; a variant of it
    /// drawn again is not kept twice; and once its file changes, every variant is compiled again.
    /// </summary>
    [Fact]
    public void AVariantIsCompiledAgainOnlyWhenWhatItIsMadeOfChanges()
    {
        using (World first = Project())
        {
            EditorViewModel editor = Editor(first, Assets);
            Draw(editor, Warm, Cold);
            Landed(editor);
        }

        string artifact = Directory.GetFiles(Path.Combine(Cache, "shaders"), "*.spv", SearchOption.AllDirectories).First();
        DateTime written = File.GetLastWriteTimeUtc(artifact);
        var record = new VariantCache();
        record.Open(Cache, _game);
        string stamp = record.Of(Plain)[0].Stamp;

        using World world = Project();
        EditorViewModel again = Editor(world, Assets);
        Draw(again, Warm);
        Assert.True(again.Variants.IsCompiling(Plain), "looked at, the first time it is drawn");
        Landed(again);

        Assert.Equal(2, again.Variants.Cache.Of(Plain).Count);
        Assert.Equal(written, File.GetLastWriteTimeUtc(artifact));
        Assert.All(again.Variants.Cache.Of(Plain), variant => Assert.Equal(stamp, variant.Stamp));

        File.WriteAllText(Shader, PlainText.Replace("2.0", "3.0", StringComparison.Ordinal));
        again.Variants.Changed();
        again.Show();
        Landed(again);

        Assert.All(again.Variants.Cache.Of(Plain), variant => Assert.NotEqual(stamp, variant.Stamp));
        Assert.NotEqual(written, File.GetLastWriteTimeUtc(artifact));
    }

    /// <summary>
    /// A mistake in a shader is said with where it is, in its inspector and in the log, and the
    /// variants compiled before it are kept; mended, it compiles again and says nothing.
    /// </summary>
    [Fact]
    public void AMistakeIsSaidAndWhatCompiledBeforeIsKept()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Draw(editor, Warm);
        Landed(editor);
        string stamp = editor.Variants.Cache.Of(Plain)[0].Stamp;

        LogReader reader = LogReader.FromNow();
        File.WriteAllText(Shader, PlainText.Replace("params.color * 2.0", "paramz.color * 2.0", StringComparison.Ordinal));
        editor.Variants.Changed();
        editor.Show();
        Landed(editor);

        string problem = Assert.IsType<string>(editor.Variants.ProblemOf(Plain));
        Assert.True(problem.StartsWith("plain.wgsl:", StringComparison.Ordinal), problem);
        Assert.Contains("paramz", problem, StringComparison.Ordinal);
        Assert.Equal(stamp, editor.Variants.Cache.Of(Plain)[0].Stamp);
        Assert.True(File.Exists(Artifact(editor, Warm)));

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "shader" && entry.Severity == LogSeverity.Error
            && entry.Message.StartsWith("plain.wgsl did not compile, so the 1 variant compiled before is kept:", StringComparison.Ordinal));

        File.WriteAllText(Shader, PlainText);
        editor.Variants.Changed();
        editor.Show();
        Landed(editor);
        Assert.Null(editor.Variants.ProblemOf(Plain));
    }

    /// <summary>Clear forgets a shader's variants and deletes their SPIR-V; drawn again, each is collected again.</summary>
    [Fact]
    public void ClearForgetsAShadersVariants()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Draw(editor, Warm);
        Landed(editor);
        string artifact = Artifact(editor, Warm);
        int version = editor.Variants.VersionOf(Plain);

        editor.Variants.Clear(Plain);

        Assert.Empty(editor.Variants.Cache.Of(Plain));
        Assert.False(File.Exists(artifact));
        Assert.NotEqual(version, editor.Variants.VersionOf(Plain));

        Draw(editor, Warm);
        Landed(editor);
        Assert.True(Assert.Single(editor.Variants.Cache.Of(Plain)).Compiled);
    }

    /// <summary>
    /// Use Compiled Shaders draws from the compiled variants and says so; a variant compiled while it
    /// is on is given to the world as it lands; and it turns off again.
    /// </summary>
    [Fact]
    public void UseCompiledShadersIsSaidAndTurnsOffAgain()
    {
        LogReader reader = LogReader.FromNow();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Draw(editor, Warm);
        Landed(editor);

        editor.Variants.SetUseCompiled(true);
        Assert.True(editor.Variants.UseCompiled);
        Draw(editor, Cold);
        Landed(editor);
        Assert.All(editor.Variants.Cache.Of(Plain), variant => Assert.True(variant.Compiled));

        editor.Variants.SetUseCompiled(false);
        Assert.False(editor.Variants.UseCompiled);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "shader" && entry.Message == "the game's shaders are drawn from their compiled variants, as a built game draws them");
        Assert.Contains(said, entry => entry.Source == "shader" && entry.Message == "the game's shaders are drawn from their text again");
        Assert.DoesNotContain(said, entry => entry.Source == "shader" && entry.Severity == LogSeverity.Error);
    }

    /// <summary>
    /// A shader picked in the Project panel shows its variants: how many, how big, what every one
    /// shares folded into one line, and a row each with only its own switches and its size — an
    /// unsigned number without WGSL's <c>u</c> — and its text under them.
    /// </summary>
    [Fact]
    public void AShadersInspectorListsWhatMakesEachVariantAnotherProgram()
    {
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        ShaderViewModel inspected = Inspector(editor);

        Assert.Equal("shader", inspected.Kind);
        Assert.Equal(Plain, inspected.Shader);
        Assert.Equal("0 collected · 0 compiled", inspected.Counts);
        Assert.StartsWith("None yet", inspected.NoVariants, StringComparison.Ordinal);
        Assert.False(inspected.Clear.CanExecute(null));
        Assert.Contains(inspected.Text.Lines, line => line.Contains("@if(WARM)", StringComparison.Ordinal));

        Draw(editor, Warm, Cold);
        Assert.True(inspected.Refresh());
        Assert.True(inspected.Compiling);
        Assert.Equal(["", ""], inspected.Rows.Select(row => row.Size));
        Landed(editor);
        Assert.True(inspected.Refresh());
        Assert.False(inspected.Refresh(), "nothing new");

        Assert.Equal("2 collected · 2 compiled", inspected.Counts);
        Assert.Equal(["MATERIAL_BIND_GROUP=3"], inspected.Shared);
        Assert.Equal([1, 2], inspected.Rows.Select(row => row.Number));
        Assert.Equal(["WARM"], inspected.Rows[0].Switches);
        Assert.Empty(inspected.Rows[1].Switches);
        Assert.All(inspected.Rows, row => Assert.Matches(@"^[\d.]+ (bytes|KB)$", row.Size));
        Assert.Matches(@"^[\d.]+ (bytes|KB) · [\d.]+ (bytes|KB) packed$", inspected.Sizes);
        Assert.Empty(inspected.NoVariants);

        inspected.Clear.Execute(null);
        Assert.Equal("0 collected · 0 compiled", inspected.Counts);
        Assert.Empty(inspected.Rows);
    }

    /// <summary>
    /// The cache's record survives the editor; one from another build, or one that cannot be read,
    /// is no record, and the game's list still says which variants there are.
    /// </summary>
    [Fact]
    public void TheVariantRecordIsReadBackAsItWasWritten()
    {
        var cache = new VariantCache();
        cache.Open(Cache, _game);
        Assert.True(cache.Collect(Plain, Warm));
        Assert.False(cache.Collect(Plain, Warm));
        Assert.True(cache.Collect(Plain, Cold));
        cache.Record(Plain, Warm, "abc", new CompiledShader(4096, 1024, 2.5f));

        // Read back in the list's order, which is the switches'.
        var read = new VariantCache();
        read.Open(Cache, _game);
        Assert.Equal(cache.Of(Plain).OrderBy(variant => variant.Switches, StringComparer.Ordinal), read.Of(Plain));
        Assert.Equal([Plain], read.Shaders);
        Assert.Equal(new CachedVariant(Warm, "abc", new CompiledShader(4096, 1024, 2.5f)), read.Of(Plain)[1]);
        Assert.False(read.Of(Plain)[0].Compiled);
        Assert.NotEqual(read.ArtifactOf(Plain, Warm), read.ArtifactOf(Plain, Cold));
        Assert.NotEqual(read.ArtifactOf(Plain, Warm), read.ArtifactOf("other.wgsl", Warm));

        string manifest = Path.Combine(Cache, VariantCache.ManifestName);
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"version\": 2", "\"version\": 99", StringComparison.Ordinal));
        read.Open(Cache, _game);
        Assert.Equal([Cold, Warm], read.Of(Plain).Select(variant => variant.Switches));
        Assert.All(read.Of(Plain), variant => Assert.False(variant.Compiled));
        Assert.Null(read.Problem);

        File.WriteAllText(manifest, "{ not json");
        read.Open(Cache, _game);
        Assert.Equal([Cold, Warm], read.Of(Plain).Select(variant => variant.Switches));
        Assert.Contains("could not be read", read.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each variant drawn is written into the game's settings as it is drawn, a line each, in order:
    /// a game with no cache, as a fresh copy of it has, still lists them, compiled or not.
    /// </summary>
    [Fact]
    public void AVariantDrawnIsWrittenIntoTheGamesList()
    {
        using (World world = Project())
        {
            EditorViewModel editor = Editor(world, Assets);
            Draw(editor, Warm, Cold);
            Landed(editor);
        }

        Assert.Equal(
            """
            {
              "abyssShaderVariants": 1,
              "shaders": {
                "shaders/plain.wgsl": [
                  ["MATERIAL_BIND_GROUP=3u"],
                  ["MATERIAL_BIND_GROUP=3u", "WARM"]
                ]
              }
            }

            """.Replace("\r\n", "\n", StringComparison.Ordinal),
            File.ReadAllText(List));

        Directory.Delete(Cache, recursive: true);
        using World again = Project();
        EditorViewModel fresh = Editor(again, Assets);
        Assert.Equal([Cold, Warm], fresh.Variants.Cache.Of(Plain).Select(variant => variant.Switches));
        Assert.All(fresh.Variants.Cache.Of(Plain), variant => Assert.False(variant.Compiled));
    }

    /// <summary>
    /// A game whose cache collected variants before there was a list is given its list from them,
    /// once: a list deleted after is not brought back.
    /// </summary>
    [Fact]
    public void AGameWithNoListIsGivenOneFromItsCacheOnce()
    {
        Directory.CreateDirectory(Cache);
        File.WriteAllText(Path.Combine(Cache, VariantCache.ManifestName), $$"""
            {
              "version": 1,
              "shaders": {
                "{{Plain}}": [
                  { "switches": "{{Warm}}", "stamp": "abc", "bytes": 4096, "packed": 1024, "milliseconds": 2.5 }
                ]
              }
            }
            """);

        var cache = new VariantCache();
        cache.Open(Cache, _game);
        Assert.True(File.Exists(List));
        Assert.Equal([Warm], ShaderVariantList.Read(_game).Of(Plain));
        Assert.Equal(new CachedVariant(Warm, "abc", new CompiledShader(4096, 1024, 2.5f)), Assert.Single(cache.Of(Plain)));

        File.Delete(List);
        cache.Open(Cache, _game);
        Assert.False(File.Exists(List));
        Assert.Empty(cache.Of(Plain));
    }

    /// <summary>
    /// A list that cannot be read — a merge that left both sides in it — is left as it is and said
    /// once; the variants drawn meanwhile are kept, and not written over it.
    /// </summary>
    [Fact]
    public void AListThatCannotBeReadIsLeftAsItIs()
    {
        const string Merged = """
            {
              "abyssShaderVariants": 1,
              "shaders": {
                "shaders/plain.wgsl": [
            <<<<<<< HEAD
                  ["MATERIAL_BIND_GROUP=3u"]
            =======
                  ["MATERIAL_BIND_GROUP=3u", "WARM"]
            >>>>>>> theirs
                ]
              }
            }
            """;
        Directory.CreateDirectory(Path.GetDirectoryName(List)!);
        File.WriteAllText(List, Merged);

        LogReader reader = LogReader.FromNow();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Draw(editor, Warm);
        Draw(editor, Cold);
        Landed(editor);

        Assert.Equal(Merged, File.ReadAllText(List));
        Assert.Equal([Warm, Cold], editor.Variants.Cache.Of(Plain).Select(variant => variant.Switches));

        List<LogEntry> said = [];
        reader.Read(said);
        LogEntry warned = Assert.Single(said, entry => entry.Source == "shader" && entry.Severity == LogSeverity.Warning);
        Assert.StartsWith("settings/shader-variants.json could not be read, so it is left as it is", warned.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Clear All empties the game's list and forgets every shader's variants, their
    /// SPIR-V deleted, and says so; drawn again, each is collected again.
    /// </summary>
    [Fact]
    public void ClearShaderVariantsEmptiesTheGamesList()
    {
        LogReader reader = LogReader.FromNow();
        using World world = Project();
        EditorViewModel editor = Editor(world, Assets);
        Draw(editor, Warm);
        Landed(editor);
        string artifact = Artifact(editor, Warm);
        Assert.True(File.Exists(artifact));

        editor.Variants.ClearAll();

        Assert.Empty(editor.Variants.Cache.Shaders);
        Assert.False(File.Exists(artifact));
        Assert.True(ShaderVariantList.Read(_game).IsEmpty);
        Assert.Contains("\"shaders\": {}", File.ReadAllText(List), StringComparison.Ordinal);

        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Contains(said, entry => entry.Source == "shader" && entry.Message == "the variants of 1 shader were cleared, each collected again as it is drawn");

        Draw(editor, Cold);
        Assert.Equal([Cold], ShaderVariantList.Read(_game).Of(Plain));
    }

    private static ShaderViewModel Inspector(EditorViewModel editor)
    {
        ProjectViewModel project = editor.Project;
        project.OpenFolder(project.FolderAt("shaders")!);
        project.Picked = project.Entries.Single(entry => entry.Path == "shaders/" + Plain);
        return Assert.IsType<ShaderViewModel>(project.Inspected);
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}

