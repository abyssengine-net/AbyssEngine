using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A key for each entry of each of a game's string tables, written from the tables and their
/// sidecars: a class for each table named for its file, a key for each entry by its name holding the
/// table's identity and the entry's, its summary what the default language says.
/// </summary>
public sealed class StringsGeneratorTests
{
    private const string Game = @"C:\Game";
    private const string Assets = @"C:\Game\assets";

    private const string MenuId = "0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b";
    private const string HudId = "1a2b3c4d5e6f47a8b9c0d1e2f3a4b5c6";

    private static (string Path, string Text) File(string relative, string text) =>
        ($@"{Assets}\{relative.Replace('/', '\\')}", text);

    private static (string Path, string Text) Sidecar(string relative, string guid) =>
        File(relative + ".abyss", $$"""{ "version": 3, "guid": "{{guid}}" }""");

    private static readonly (string Path, string Text)[] Project =
    [
        File("localization/main menu.strings", """
            { "abyssStrings": 1, "nextId": 7, "entries": {
              "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
              "Settings": { "id": 2, "text": { "ru": "Настройки" } },
              "class": { "id": 3, "text": { "en": "A <class>" } },
              "MainMenu": { "id": 6, "text": { "en": "The menu" } }
            } }
            """),
        Sidecar("localization/main menu.strings", MenuId),
        File("hud.strings", """
            { "abyssStrings": 1, "entries": {
              "Coins": { "id": 1, "plural": "count", "text": { "en": { "one": "{count} coin", "other": "{count} coins" } } }
            } }
            """),
        Sidecar("hud.strings", HudId),
        File("other/hud.strings", """{ "abyssStrings": 1, "entries": { "Lives": { "id": 1 } } }"""),
        Sidecar("other/hud.strings", "33333333333333333333333333333333"),
        File("no sidecar.strings", """{ "abyssStrings": 1, "entries": { "Gone": { "id": 1 } } }"""),
        ($@"{Game}\settings\localization.json", """{ "abyssLocalization": 1, "enabled": true, "languages": ["en", "ru"], "default": "en" }"""),
    ];

    /// <summary>
    /// Each table is a class named for its file, a second of one name with a number after it; each
    /// entry a key by its name holding the two identities and its name, a reserved word with an @
    /// before it and the table's own name an _ after; its summary the default language's text or form.
    /// A table with no sidecar has no identity, so no keys.
    /// </summary>
    [Fact]
    public void EachEntryHasAKeyInItsTablesClass()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static string Keys()
                {
                    global::Abyss.Core.StringKey play = Strings.MainMenu.Play;
                    global::Abyss.Core.StringKey settings = Strings.MainMenu.Settings;
                    global::Abyss.Core.StringKey reserved = Strings.MainMenu.@class;
                    global::Abyss.Core.StringKey same = Strings.MainMenu.MainMenu_;
                    global::Abyss.Core.StringKey coins = Strings.Hud.Coins;
                    global::Abyss.Core.StringKey lives = Strings.Hud2.Lives;
                    return play.Name + coins.Name;
                }
            }
            """;

        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(code, Project);
        Assert.Empty(diagnostics);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        Assert.Contains("internal static class Strings", generated, StringComparison.Ordinal);
        Assert.Contains($"internal static readonly global::Abyss.Core.StringKey Play = new(new global::Abyss.Core.AssetGuid(new global::System.Guid(\"{MenuId}\")), 1u, \"MainMenu.Play\");", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>Play: \"Play\".</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>Settings.</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>class: \"A &lt;class&gt;\".</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("/// <summary>Coins: \"{count} coin\".</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("6u, \"MainMenu.MainMenu\"", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Gone", generated, StringComparison.Ordinal);
    }

    /// <summary>An entry taken out of its table is a build error where code names it.</summary>
    [Fact]
    public void AnEntryTakenOutIsABuildError()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static global::Abyss.Core.StringKey Key() => Strings.MainMenu.Credits;
            }
            """;

        (Compilation output, _, _) = Run(code, Project);
        Assert.Contains(output.GetDiagnostics(), diagnostic => diagnostic.Id == "CS0117" && diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("Credits", StringComparison.Ordinal));
    }

    /// <summary>A table that cannot be read is a warning naming it and why, its keys left out, the others still written.</summary>
    [Fact]
    public void ATableThatCannotBeReadIsAWarning()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game;",
            [
                .. Project,
                File("broken.strings", """{ "abyssStrings": 1, "entries": { "Bad Name": { "id": 1 } } }"""),
                Sidecar("broken.strings", "44444444444444444444444444444444"),
                File("noid.strings", """{ "abyssStrings": 1, "entries": { "A": { "id": 1.5 } } }"""),
                Sidecar("noid.strings", "55555555555555555555555555555555"),
                File("notjson.strings", "nope"),
                Sidecar("notjson.strings", "66666666666666666666666666666666"),
            ]);

        Assert.Equal(3, diagnostics.Count(diagnostic => diagnostic.Id == "ABYSS042"));
        Assert.Contains(diagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Warning && diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture).Contains("broken.strings", StringComparison.Ordinal));
        Assert.Contains("Strings.MainMenu".Split('.')[1], generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>A package's keys are public; a project neither a game nor a package, or with no assets, has none.</summary>
    [Fact]
    public void APackagesKeysArePublic()
    {
        (_, string package, _) = Run("namespace Space.Game;", Project, isGame: false, isPackage: true);
        Assert.Contains("public static class Strings", package, StringComparison.Ordinal);
        Assert.Contains("public static readonly global::Abyss.Core.StringKey Play", package, StringComparison.Ordinal);

        (_, string other, _) = Run("namespace Space.Game;", Project, isGame: false);
        Assert.Empty(other);
        (_, string unplaced, _) = Run("namespace Space.Game;", Project, assets: null);
        Assert.Empty(unplaced);
    }

    private static (Compilation Output, string Generated, IReadOnlyList<Diagnostic> Diagnostics) Run(
        string source,
        IReadOnlyList<(string Path, string Text)> files,
        bool isGame = true,
        string? assets = Assets,
        bool isPackage = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "StringsGeneratorTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var global = new Dictionary<string, string> { ["build_property.RootNamespace"] = "Space.Game" };
        if (isGame)
        {
            global["build_property.AbyssGame"] = "true";
        }

        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
            global["build_property.AbyssPackageId"] = "acme.demo";
        }

        if (assets is not null)
        {
            global["build_property.AbyssAssets"] = assets;
        }

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(
                [new StringsGenerator().AsSourceGenerator()],
                [.. files.Select(file => (AdditionalText)new Text(file.Path, file.Text))],
                optionsProvider: new Options(global))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);
        GeneratorRunResult run = driver.GetRunResult().Results.Single();
        return (output, string.Join("\n", run.GeneratedSources.Select(found => found.SourceText.ToString())), run.Diagnostics);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.StringKey).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    private sealed class Text(string path, string text) : AdditionalText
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
