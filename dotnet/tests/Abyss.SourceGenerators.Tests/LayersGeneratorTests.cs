using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>Layers</c>: a game's layers named in its code from its <c>settings/layers.json</c>, each the
/// layer's number, so one renamed or taken away is a compile error.
/// </summary>
public sealed class LayersGeneratorTests
{
    private const string Named = """
        {
          "abyssLayers": 1,
          "layers": [
            { "layer": 8, "name": "Player" },
            { "layer": 9, "name": "player bullets" },
            { "layer": 10, "name": "Player-Bullets" },
            { "layer": 11, "name": "Say \"hi\" <now> & go" }
          ]
        }
        """;

    /// <summary>Each named layer is a constant of its number, Default the first, a game's code building against them.</summary>
    [Fact]
    public void EachNamedLayerIsAConstantOfItsNumber()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            """
            namespace Space.Game;

            public static class Uses
            {
                public static int[] All => [Layers.Default, Layers.Player, Layers.PlayerBullets, Layers.PlayerBullets2, Layers.SayHiNowGo];
                public static Abyss.Core.LayerMask Mask => Abyss.Core.LayerMask.Of(Layers.Player, Layers.PlayerBullets);
            }
            """,
            Named,
            isGame: true);

        Assert.Empty(diagnostics);
        Assert.Empty(output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Contains("namespace Space.Game;", generated, StringComparison.Ordinal);
        Assert.Contains("internal static class Layers", generated, StringComparison.Ordinal);
        Assert.Contains("public const int Default = 0;", generated, StringComparison.Ordinal);
        Assert.Contains("public const int Player = 8;", generated, StringComparison.Ordinal);
        Assert.Contains("public const int PlayerBullets2 = 10;", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>Layer 11, Say \"hi\" &lt;now&gt; &amp; go.</summary>", generated, StringComparison.Ordinal);
    }

    /// <summary>A game with no file has Default alone; a project that is not a game has nothing written.</summary>
    [Fact]
    public void AGameWithNoFileHasDefaultAlone()
    {
        (_, string game, _) = Run("namespace Space.Game;", null, isGame: true);
        Assert.Contains("public const int Default = 0;", game, StringComparison.Ordinal);
        Assert.Single(game.Split("public const int")[1..]);

        (_, string package, _) = Run("namespace Space.Game;", Named, isGame: false);
        Assert.Empty(package);
    }

    /// <summary>A file that is not layers is said where it is, and Default alone is written so the rest of the game builds.</summary>
    [Theory]
    [InlineData("""{"layers": []}""")]
    [InlineData("""{"abyssLayers": 1, "layers": [{"layer": 40, "name": "Far"}]}""")]
    [InlineData("""{"abyssLayers": 1, "layers": [{"layer": 3}]}""")]
    [InlineData("""{"abyssLayers": 1, "layers": [{"layer": 3, "name": "A"}, {"layer": 3, "name": "B"}]}""")]
    [InlineData("""{"abyssLayers": 1, "layers": [{"layer": 3, "name": "Water"}, {"layer": 4, "name": "water"}]}""")]
    [InlineData("""{"abyssLayers": 1, "layers": [{"layer": 3, "name": "Default"}]}""")]
    [InlineData("not json")]
    public void AFileThatIsNotLayersIsSaid(string text)
    {
        (_, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run("namespace Space.Game;", text, isGame: true);

        Diagnostic said = Assert.Single(diagnostics);
        Assert.Equal("ABYSS029", said.Id);
        Assert.EndsWith("layers.json", said.Location.GetLineSpan().Path, StringComparison.Ordinal);
        Assert.Contains("public const int Default = 0;", generated, StringComparison.Ordinal);
    }

    private static (Compilation Output, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Run(string source, string? layers, bool isGame)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "LayersGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        AdditionalText[] files = layers is null ? [] : [new File(@"C:\Game\settings\layers.json", layers)];
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new LayersGenerator().AsSourceGenerator()], files, optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), run.Diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.LayerMask).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class File(string path, string text) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(text);
    }

    private sealed class Options(Dictionary<string, string> global) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Values(global);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new Values([]);

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new Values([]);
    }

    private sealed class Values(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) => values.TryGetValue(key, out value);
    }
}
