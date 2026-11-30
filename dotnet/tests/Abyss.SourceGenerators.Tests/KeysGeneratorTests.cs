using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A list of settings marked <c>[Keys]</c> gives a game a class of keys, one for each item of the
/// game's file named as its <c>[KeyName]</c> says: the game's own settings', and a package's, as its
/// assembly says them. A name no key can have, and one two items share, is passed over and said; two
/// lists making the same class are said; and what cannot make keys is refused where it is written.
/// </summary>
public sealed class KeysGeneratorTests
{
    private const string Shop = """
        using System.Collections.Generic;
        using Abyss.Core;

        namespace Space.Shop
        {
            public sealed record Product(string Name);

            [ProjectSettings("Shop")]
            public sealed partial class ShopSettings
            {
                [Keys("Products", typeof(Product))]
                public List<ProductEntry> Products { get; set; } = [];
            }

            public sealed partial class ProductEntry
            {
                [KeyName] public string Name { get; set; } = "";
                public string Id { get; set; } = "";
            }
        }
        """;

    private const string File = """
        {"abyssSettings": 1, "fields": {"Products": [
          {"Name": "Gems100", "Id": "gems_100"},
          {"Name": "RemoveAds", "Id": "remove_ads"},
          {"Name": "9lives", "Id": "nine"},
          {"Name": "Gems100", "Id": "again"},
          {"Name": "class", "Id": "word"}
        ]}}
        """;

    /// <summary>
    /// A game's own settings give it a key for each item in its file, in order, and All of them; names
    /// no key can have, and one an item before it had, are passed over, each said where the file is.
    /// Code naming a key builds.
    /// </summary>
    [Fact]
    public void AGamesSettingsGiveItAKeyForEachItem()
    {
        const string use = """
            namespace Space.Game { internal static class Uses { internal static readonly object Bought = Products.Gems100; } }
            """;

        (Compilation output, string generated, ImmutableArray<Diagnostic> said) = Run([Shop, use], game: true, [("settings/shop.json", File)]);

        Assert.Contains("internal static readonly global::Space.Shop.Product Gems100 = new(\"Gems100\");", generated, StringComparison.Ordinal);
        Assert.Contains("internal static readonly global::Space.Shop.Product RemoveAds = new(\"RemoveAds\");", generated, StringComparison.Ordinal);
        Assert.Contains("All { get; } = new global::Space.Shop.Product[] { Gems100, RemoveAds };", generated, StringComparison.Ordinal);
        Assert.Contains("namespace Space.Game", generated, StringComparison.Ordinal);
        Assert.Equal(3, said.Count(diagnostic => diagnostic.Id == "ABYSS053" && diagnostic.Severity == DiagnosticSeverity.Warning));
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
    }

    /// <summary>A game with no file of them gets the class with no keys, and what is not a game gets nothing.</summary>
    [Fact]
    public void NoFileGivesTheClassNoKeysAndNoGameGivesNothing()
    {
        (Compilation output, string generated, _) = Run([Shop], game: true, []);
        Assert.Contains("internal static class Products", generated, StringComparison.Ordinal);
        Assert.Contains("new global::Space.Shop.Product[] {  };", generated, StringComparison.Ordinal);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        (_, string none, _) = Run([Shop], game: false, [("settings/shop.json", File)]);
        Assert.DoesNotContain("class Products", none, StringComparison.Ordinal);
    }

    /// <summary>
    /// A package's settings give the game their keys, from the game's file, as the package's assembly
    /// says them; a game's own list making the same class is said, and the game's own kept.
    /// </summary>
    [Fact]
    public void APackagesSettingsGiveTheGameTheirKeys()
    {
        CSharpCompilation package = Compilation("Acme.Shop", [Shop.Replace("Space.Shop", "Acme.Shop", StringComparison.Ordinal)], library: true);
        CSharpGeneratorDriver.Create(new SettingsGenerator()).RunGeneratorsAndUpdateCompilation(package, out Compilation built, out _);
        MetadataReference image = Image(built);

        (Compilation output, string generated, _) = Run([], game: true, [("settings/shop.json", File)], [image]);
        Assert.Contains("internal static readonly global::Acme.Shop.Product Gems100 = new(\"Gems100\");", generated, StringComparison.Ordinal);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        (_, string both, ImmutableArray<Diagnostic> said) = Run([Shop], game: true, [("settings/shop.json", File)], [image]);
        Assert.Contains("global::Space.Shop.Product Gems100", both, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Acme.Shop.Product Gems100", both, StringComparison.Ordinal);
        Assert.Single(said, diagnostic => diagnostic.Id == "ABYSS052");
    }

    /// <summary>What cannot make keys, or name one, is refused where it is written.</summary>
    [Theory]
    [InlineData("""[Keys("Products", typeof(Product))] public Entry? One { get; set; }""")]
    [InlineData("""[Keys("Products", typeof(Product))] public List<Plain> Plains { get; set; } = [];""")]
    [InlineData("""[Keys("Products", typeof(Product))] public List<Twice> Twice { get; set; } = [];""")]
    [InlineData("""[Keys("Products", typeof(Mute))] public List<Entry> Entries { get; set; } = [];""")]
    [InlineData("""[Keys("class", typeof(Product))] public List<Entry> Entries { get; set; } = [];""")]
    [InlineData("""public Holder Held { get; set; } = new();""")]
    [InlineData("""public List<Counted> Counted { get; set; } = [];""")]
    public void WhatCannotMakeKeysIsRefused(string member)
    {
        string source = $$"""
            using System.Collections.Generic;
            using Abyss.Core;
            public sealed record Product(string Name);
            public sealed class Mute { }
            [ProjectSettings("S")] public sealed partial class S { {{member}} }
            public sealed partial class Entry { [KeyName] public string Name { get; set; } = ""; }
            public sealed partial class Plain { public string Name { get; set; } = ""; }
            public sealed partial class Twice { [KeyName] public string A { get; set; } = ""; [KeyName] public string B { get; set; } = ""; }
            public sealed partial class Holder { [Keys("Products", typeof(Product))] public List<Entry> Entries { get; set; } = []; }
            public sealed partial class Counted { [KeyName] public int Count; }
            """;

        CSharpGeneratorDriver.Create(new SettingsGenerator()).RunGeneratorsAndUpdateCompilation(Compilation("Refused", [source], library: true), out _, out ImmutableArray<Diagnostic> said);
        Diagnostic refused = Assert.Single(said);
        Assert.Equal(("ABYSS051", DiagnosticSeverity.Error), (refused.Id, refused.Severity));
    }

    private static (Compilation Output, string Generated, ImmutableArray<Diagnostic> Said) Run(
        string[] sources,
        bool game,
        (string Path, string Text)[] files,
        MetadataReference[]? more = null)
    {
        CSharpCompilation compilation = Compilation("Game", sources, library: true, more);
        Dictionary<string, string> properties = game
            ? new() { ["build_property.AbyssGame"] = "true", ["build_property.RootNamespace"] = "Space.Game" }
            : [];
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(
                [new SettingsGenerator().AsSourceGenerator(), new KeysGenerator().AsSourceGenerator()],
                additionalTexts: [.. files.Select(file => (AdditionalText)new Text(file.Path, file.Text))],
                optionsProvider: new Options(properties))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out ImmutableArray<Diagnostic> said);
        string generated = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString()));
        return (output, generated, said);
    }

    private static MetadataReference Image(Compilation compilation)
    {
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static CSharpCompilation Compilation(string name, string[] sources, bool library, MetadataReference[]? more = null) => CSharpCompilation.Create(
        assemblyName: name,
        syntaxTrees: [.. sources.Select(source => CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)))],
        references: [.. MetadataReferences, .. more ?? []],
        options: new CSharpCompilationOptions(library ? OutputKind.DynamicallyLinkedLibrary : OutputKind.ConsoleApplication, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(ProjectSettingsAttribute).Assembly;
        _ = typeof(JsonElement).Assembly;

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
