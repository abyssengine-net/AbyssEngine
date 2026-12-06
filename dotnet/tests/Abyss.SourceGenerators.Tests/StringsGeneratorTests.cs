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
        File(relative + ".abyss", $$"""{ "version": 1, "guid": "{{guid}}" }""");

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
                    global::Abyss.Core.LocalizedText coins = Strings.Hud.Coins(5);
                    global::Abyss.Core.StringKey lives = Strings.Hud2.Lives;
                    return play.Name + coins.Key.Name;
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

    /// <summary>
    /// An entry whose text has arguments is a method taking each, in the order the default language's
    /// text names them, each a parameter's word of its name - a style, and braces written twice, no
    /// argument - its plural's first where no text names it; what it gives is the key, and each
    /// argument by its name as the text writes it, of the kind its value is.
    /// </summary>
    [Fact]
    public void AnEntryWithArgumentsIsAMethodTakingEach()
    {
        const string code = """
            using System.Linq;

            namespace Space.Game;

            public static class Probe
            {
                public static string Run()
                {
                    global::Abyss.Core.LocalizedText[] texts =
                    [
                        Strings.Shop.Gold(1234, price: 9.5),
                        Strings.Shop.Hello("Ada", hp: 3, xmlFile: "a.xml", @class: "Mage", _0: 0, count: 1, count2: 2.5m),
                        Strings.Shop.Left(count: 1),
                        Strings.Shop.Lives(name: "Ada", n: 3),
                    ];
                    global::Abyss.Core.StringKey plain = Strings.Shop.Plain;
                    return string.Join("|", texts.Select(text =>
                        $"{text.Key.Table.Value:N} {text.Key.Entry} {text.Key.Name}(" + string.Join(", ", text.Arguments.ToArray().Select(argument => $"{argument.Name}={argument.Value}:{argument.Kind}")) + ")"))
                        + "|" + plain.Name;
                }
            }
            """;
        const string shop = "9f8e7d6c5b4a49388776655443322110";

        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(code,
        [
            .. Project,
            File("shop.strings", """
                { "abyssStrings": 1, "entries": {
                  "Gold": { "id": 1, "text": { "en": "{gold} gold, {price:0.00} each, {{gold}} {gold}", "ru": "{gold} золота по {price:0.00}" } },
                  "Hello": { "id": 2, "text": { "en": "{Player Name}, {HP} HP, {XMLFile}, {class}, {0}, {count}, {Count}" } },
                  "Left": { "id": 3, "plural": "count", "text": { "en": { "one": "Last one", "other": "Some left" } } },
                  "Lives": { "id": 4, "plural": "n", "text": { "en": { "one": "{name} has one life", "other": "{name} has {n} lives" } } },
                  "Plain": { "id": 5, "text": { "en": "Shop" } }
                } }
                """),
            Sidecar("shop.strings", shop),
        ]);

        Assert.Empty(diagnostics);
        Assert.Contains("/// <summary>Gold: \"{gold} gold, {price:0.00} each, {{gold}} {gold}\".</summary>", generated, StringComparison.Ordinal);
        Assert.Contains("internal static global::Abyss.Core.LocalizedText Gold(global::Abyss.Core.LocalizedValue gold, global::Abyss.Core.LocalizedValue price) =>", generated, StringComparison.Ordinal);
        Assert.Contains("internal static global::Abyss.Core.LocalizedText Lives(global::Abyss.Core.LocalizedValue name, global::Abyss.Core.LocalizedValue n) =>", generated, StringComparison.Ordinal);
        Assert.Equal(
            $"{shop} 1 Shop.Gold(gold=1234:Number, price=9.5:Number)"
            + $"|{shop} 2 Shop.Hello(Player Name=Ada:Text, HP=3:Number, XMLFile=a.xml:Text, class=Mage:Text, 0=0:Number, count=1:Number, Count=2.5:Number)"
            + $"|{shop} 3 Shop.Left(count=1:Number)"
            + $"|{shop} 4 Shop.Lives(name=Ada:Text, n=3:Number)"
            + "|Shop.Plain",
            Invoke(output, "Space.Game.Probe", "Run"));
    }

    /// <summary>
    /// A wrong argument's name, a missing argument and an extra one are each a build error where code
    /// gives them, and so is a string with arguments named as a key.
    /// </summary>
    [Fact]
    public void AWrongMissingOrExtraArgumentIsABuildError()
    {
        const string code = """
            namespace Space.Game;

            public static class Probe
            {
                public static object Wrong() => Strings.Hud.Coins(cuont: 1);

                public static object Missing() => Strings.Hud.Coins();

                public static object Extra() => Strings.Hud.Coins(1, 2);

                public static global::Abyss.Core.StringKey Key() => Strings.Hud.Coins;
            }
            """;

        (Compilation output, _, _) = Run(code, Project);
        string[] errors = [.. output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(diagnostic => diagnostic.Id).Distinct().Order(StringComparer.Ordinal)];
        Assert.Equal(["CS0428", "CS1501", "CS1739", "CS7036"], errors);
    }

    /// <summary>
    /// A translation naming an argument its default language's text does not is a warning naming the
    /// entry, the argument and both languages, the argument no parameter; with no default language
    /// known, every language's arguments are the entry's, and nothing is warned of.
    /// </summary>
    [Fact]
    public void ATranslationsOwnArgumentIsAWarning()
    {
        (string Path, string Text)[] talk =
        [
            File("talk.strings", """
                { "abyssStrings": 1, "entries": {
                  "Coins": { "id": 1, "text": { "en": "{count} coins", "ru": "{cuont} монет, {count}" } }
                } }
                """),
            Sidecar("talk.strings", "77777777777777777777777777777777"),
        ];

        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            "namespace Space.Game; public static class Probe { public static object Coins() => Strings.Talk.Coins(count: 1); }",
            [.. Project, .. talk]);
        Diagnostic stray = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS070", DiagnosticSeverity.Warning), (stray.Id, stray.Severity));
        Assert.Equal(
            "Coins in talk.strings names {cuont} in ru, which its en text does not, so code has no parameter for it and players see it as written: name the argument in the en text too, or fix its name in ru",
            stray.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Contains("Coins(global::Abyss.Core.LocalizedValue count) =>", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

        (Compilation unsettled, _, IReadOnlyList<Diagnostic> quiet) = Run(
            "namespace Space.Game; public static class Probe { public static object Coins() => Strings.Talk.Coins(count: 1, cuont: 2); }",
            [.. Project.Where(file => !file.Path.EndsWith("localization.json", StringComparison.Ordinal)), .. talk]);
        Assert.Empty(quiet);
        Assert.DoesNotContain(unsettled.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
    }

    /// <summary>
    /// A string with more arguments than a method takes is a warning saying so, and a key, filled in by
    /// the arguments' names; one with as many as a method takes is a method.
    /// </summary>
    [Fact]
    public void AStringWithMoreArgumentsThanAMethodTakesIsAKey()
    {
        (Compilation output, string generated, IReadOnlyList<Diagnostic> diagnostics) = Run(
            """
            namespace Space.Game;

            public static class Probe
            {
                public static global::Abyss.Core.StringKey Lots() => Strings.Long.Lots;

                public static object Eight() => Strings.Long.Eight(1, 2, 3, 4, 5, 6, 7, 8);
            }
            """,
            [
                .. Project,
                File("long.strings", """
                    { "abyssStrings": 1, "entries": {
                      "Lots": { "id": 1, "text": { "en": "{a}{b}{c}{d}{e}{f}{g}{h}{i}" } },
                      "Eight": { "id": 2, "text": { "en": "{a}{b}{c}{d}{e}{f}{g}{h}" } }
                    } }
                    """),
                Sidecar("long.strings", "88888888888888888888888888888888"),
            ]);

        Diagnostic many = Assert.Single(diagnostics);
        Assert.Equal(("ABYSS071", DiagnosticSeverity.Warning), (many.Id, many.Severity));
        Assert.Contains("Lots in long.strings has 9 arguments, more than the 8", many.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("internal static readonly global::Abyss.Core.StringKey Lots =", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(output.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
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

    /// <summary>Builds <paramref name="output"/> and calls a static method of it that takes nothing, giving what it gives.</summary>
    private static object? Invoke(Compilation output, string type, string method)
    {
        using var built = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = output.Emit(built);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        var context = new System.Runtime.Loader.AssemblyLoadContext(type, isCollectible: true);
        try
        {
            built.Position = 0;
            return context.LoadFromStream(built).GetType(type, throwOnError: true)!.GetMethod(method)!.Invoke(null, null);
        }
        finally
        {
            context.Unload();
        }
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
