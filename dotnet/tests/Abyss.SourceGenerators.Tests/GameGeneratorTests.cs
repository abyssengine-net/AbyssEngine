using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Abyss.SourceGenerators;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// <c>AbyssGame</c>, written into a game and nothing else: every component it declares registered in
/// one call, by name rather than found by reflection, and the two ways the engine's player starts it.
/// </summary>
public sealed class GameGeneratorTests
{
    private const string Game = """
        using Abyss.Core;

        namespace Space.Game
        {
            [AbyssComponent]
            public partial struct Wobble { public float Speed; }

            // An animation event is registered beside the components.
            [AnimationEvent]
            public partial struct Footstep { public int Foot; }

            // And a project's settings, which are registered beside them too.
            [ProjectSettings("Game Rules")]
            public partial struct Rules { public float Gravity = 9f; }

            // Settings that are a class too; one that is not partial is refused and written no Register.
            [ProjectSettings("Shop")]
            public sealed partial class Shop { public string Name { get; set; } = ""; }

            [ProjectSettings("Lost")]
            public sealed class Lost { public int Count; }

            // And a kind of data asset.
            [DataAsset("Item")]
            public partial struct Item { public int Price; }

            // And an editor window's state.
            [WindowState]
            public partial struct Checking { public float Gap = 4f; }

            // Not made of plain values, so the component generator refuses it and writes it no Register.
            [AbyssComponent]
            public partial struct Named { public string Text; }

            public static partial class Holder
            {
                [AbyssComponent]
                public partial struct Inside { public int Count; }

                [AbyssComponent]
                private partial struct Hidden { public int Count; }
            }

            internal static class Program
            {
                private static int Main(string[] args) => AbyssGame.Run(args);
            }
        }

        [AbyssComponent]
        public partial struct Anywhere { public double Value; }
        """;

    /// <summary>
    /// A game gets AbyssGame: each component, animation event, project's settings, kind of data asset and editor
    /// window's state it can reach and the component generator registers, in the order of their names, and none twice;
    /// <c>Run</c> for its <c>Main</c>; and the native entry a built game's executable starts it through - and the whole
    /// compiles, its <c>Main</c> calling it.
    /// </summary>
    [Fact]
    public void AGameIsWrittenItsStart()
    {
        (Compilation output, string generated) = Run(Game, isGame: true);

        Assert.Contains("internal static partial class AbyssGame", generated, StringComparison.Ordinal);
        Assert.Contains("static partial void RegisterUi(global::Abyss.Core.World world);", generated, StringComparison.Ordinal);
        Assert.Contains("public static int Run(string[] args) =>", generated, StringComparison.Ordinal);
        Assert.Contains("[global::System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = \"abyss_game_main\")]", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.Player.RunNative(typeof(AbyssGame).Assembly, PackageAssemblies, Register, argc, argv)", generated, StringComparison.Ordinal);

        string[] registered = [.. generated.Split('\n').Select(line => line.Trim()).Where(line => line.EndsWith("(world);", StringComparison.Ordinal))];
        Assert.Equal(
            ["global::Anywhere.Register(world);", "global::Space.Game.Checking.Register(world);", "global::Space.Game.Footstep.Register(world);", "global::Space.Game.Holder.Inside.Register(world);", "global::Space.Game.Item.Register(world);", "global::Space.Game.Rules.Register(world);", "global::Space.Game.Shop.Register(world);", "global::Space.Game.Wobble.Register(world);", "RegisterUi(world);"],
            registered);

        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    /// <summary>Importers of files, and their settings, as a game and a package declare them.</summary>
    private const string Importers = """
        using Abyss.Core;

        namespace Space.Fonts
        {
            [ImportSettings]
            public partial struct FontSettings { public bool TintAll = false; public FontSettings() { } }

            [Imports(".fnt")]
            public sealed class FontImporter : FileImporter<FontSettings>
            {
                public override void Import(ImportContext context, in FontSettings settings) { }
            }

            [Imports(".pic", Version = 2)]
            public sealed class PictureImporter : FileImporter
            {
                public override void Import(ImportContext context) { }
            }

            // No importer the editor can make: abstract, without a constructor taking nothing, or no importer.
            [Imports(".abs")]
            public abstract class Unfinished : FileImporter { }

            [Imports(".arg")]
            public sealed class Argued : FileImporter
            {
                public Argued(int count) { }
                public override void Import(ImportContext context) { }
            }

            [Imports(".not")]
            public sealed class NotOne { }
        }
        """;

    /// <summary>
    /// A game's importers are registered by an editor-only plugin written for them, named by its
    /// assembly, each it can make in the order of their names; their settings registered as its other
    /// structs are; and the whole compiles. A package's are in its namespace, beside its AbyssPackage.
    /// </summary>
    [Fact]
    public void ImportersAreRegisteredByAnEditorOnlyPlugin()
    {
        (Compilation output, string generated) = Run(Importers + "\ninternal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); }", isGame: true);
        Assert.Contains("[assembly: global::Abyss.Core.AbyssPlugin<global::AbyssGame.AbyssImporters>]", generated, StringComparison.Ordinal);
        Assert.Contains("[global::Abyss.Core.EditorOnly]", generated, StringComparison.Ordinal);
        string[] importing = [.. generated.Split('\n').Select(line => line.Trim()).Where(line => line.StartsWith("schedule.ImportFiles<", StringComparison.Ordinal))];
        Assert.Equal(["schedule.ImportFiles<global::Space.Fonts.FontImporter>();", "schedule.ImportFiles<global::Space.Fonts.PictureImporter>();"], importing);
        Assert.Contains("global::Space.Fonts.FontSettings.Register(world);", generated, StringComparison.Ordinal);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));

        (Compilation package, string packaged) = Run(Importers, Package("acme.fonts", "Space.Fonts"), "Acme.Fonts", library: true);
        Assert.Contains("[assembly: global::Abyss.Core.AbyssPlugin<global::Space.Fonts.AbyssPackage.AbyssImporters>]", packaged, StringComparison.Ordinal);
        Assert.Empty(package.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));

        (_, string none) = Run("using Abyss.Core; internal static class Program { private static int Main(string[] args) => AbyssGame.Run(args); }", isGame: true);
        Assert.DoesNotContain("AbyssImporters", none, StringComparison.Ordinal);
    }

    /// <summary>A project that does not say it is a game - a library of components, a test - gets nothing.</summary>
    [Fact]
    public void WhatIsNotAGameIsWrittenNothing()
    {
        (_, string generated) = Run("using Abyss.Core; [AbyssComponent] public partial struct Wobble { public float Speed; }", isGame: false);

        Assert.DoesNotContain("AbyssGame", generated, StringComparison.Ordinal);
    }

    /// <summary>Runs both generators over the source, as a project does, saying it is a game or not.</summary>
    /// <summary>
    /// A game's component is registered by its full name - its namespace and the types it is in
    /// before its own - and one its attribute names by that name; outside a game, by its own name.
    /// </summary>
    [Fact]
    public void AGamesComponentIsNamedInFull()
    {
        const string Source = """
            using Abyss.Core;

            namespace Acme.Game
            {
                [AbyssComponent] public partial struct Wobble { public float Speed; }

                public partial class Outer
                {
                    [AbyssComponent] public partial struct Inner { public float X; }
                }

                [AbyssComponent(Name = "Lift")] public partial struct Bob { public float Y; }
            }
            """;

        string game = Run(Source, isGame: true).Generated;
        Assert.Contains("name ?? \"Acme.Game.Wobble\"", game, StringComparison.Ordinal);
        Assert.Contains("name ?? \"Acme.Game.Outer.Inner\"", game, StringComparison.Ordinal);
        Assert.Contains("name ?? \"Lift\"", game, StringComparison.Ordinal);
        Assert.Contains("name ?? \"Wobble\"", Run(Source, isGame: false).Generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game's list is registered with its components, as a list of its item named in full, one its
    /// attribute names by that name; and the whole compiles.
    /// </summary>
    [Fact]
    public void AGamesListIsRegisteredAndNamedInFull()
    {
        const string Source = """
            using System.Numerics;
            using Abyss.Core;

            namespace Acme.Game
            {
                [AbyssList] public partial struct Waypoint { public Vector3 Position; public float Wait = 0.5f; }

                [AbyssList(Name = "Loot")] public partial struct Drop { public int Item; public FixedList8<int> Rolls; }

                [AbyssComponent] public partial struct Walker { public int At; }

                public static class Program
                {
                    private static int Main(string[] args) => AbyssGame.Run(args);
                }
            }
            """;

        (Compilation output, string game) = Run(Source, isGame: true);
        Assert.Contains("public static global::Abyss.Core.ListType<Waypoint> Register(global::Abyss.Core.World world, string? name = null) =>", game, StringComparison.Ordinal);
        Assert.Contains("world.RegisterList<Waypoint>(AbyssFields, AbyssHints, name ?? \"Acme.Game.Waypoint\", new Waypoint());", game, StringComparison.Ordinal);
        Assert.Contains("world.RegisterList<Drop>(AbyssFields, AbyssHints, name ?? \"Loot\", new Drop());", game, StringComparison.Ordinal);
        Assert.Contains("new(\"Rolls.Count\", ", game, StringComparison.Ordinal);
        string[] registered = [.. game.Split('\n').Select(line => line.Trim()).Where(line => line.EndsWith("(world);", StringComparison.Ordinal) && line.StartsWith("global::", StringComparison.Ordinal))];
        Assert.Equal(["global::Acme.Game.Drop.Register(world);", "global::Acme.Game.Walker.Register(world);", "global::Acme.Game.Waypoint.Register(world);"], registered);
        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
        Assert.Contains("name ?? \"Waypoint\"", Run(Source, isGame: false).Generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// A package's code gets an <c>AbyssPackage</c> in its namespace - its components, named in full,
    /// registered in one call - and its assembly marked as the package's, naming it; and no
    /// <c>AbyssGame</c>, which is a game's alone.
    /// </summary>
    [Fact]
    public void APackageIsRegisteredByItsAbyssPackage()
    {
        (Compilation output, string generated) = Run(
            """
            using Abyss.Core;

            namespace Acme.Demo
            {
                [AbyssComponent] public partial struct Rock { public float Weight; }
            }
            """,
            Package("acme.demo", "Acme.Demo"),
            "Acme.Demo",
            library: true);

        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Contains("[assembly: global::Abyss.Core.AbyssPackageAttribute(\"acme.demo\", typeof(global::Acme.Demo.AbyssPackage))]", generated, StringComparison.Ordinal);
        Assert.Contains("namespace Acme.Demo\n{\n    /// <summary>The package acme.demo, as a game registers it", generated, StringComparison.Ordinal);
        Assert.Contains("    public static partial class AbyssPackage\n", generated, StringComparison.Ordinal);
        Assert.Contains("            global::Acme.Demo.Rock.Register(world);\n            RegisterUi(world);", generated, StringComparison.Ordinal);
        Assert.Contains("name ?? \"Acme.Demo.Rock\"", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("AbyssGame", generated, StringComparison.Ordinal);
        Assert.Contains(
            "[assembly: global::Abyss.Core.AbyssPackageAttribute(\"acme.demo\", typeof(global::Acme.Demo.AbyssPackage), \"acme.zest\", \"acme.base\")]",
            Run("namespace Acme.Demo { }", Package("acme.demo", "Acme.Demo", "acme.zest;acme.base"), "Acme.Demo", library: true).Generated,
            StringComparison.Ordinal);
        Assert.DoesNotContain("AbyssPackage", Run("namespace Acme.Demo { }", new Dictionary<string, string> { ["build_property.AbyssPackage"] = "true" }, "Acme.Demo", library: true).Generated, StringComparison.Ordinal);
    }

    /// <summary>
    /// A game registers each package it references before its own components, each after the
    /// packages it needs, whatever their order otherwise; and plays their plugins, listing their
    /// assemblies in that order. An assembly that is no package's is none of them.
    /// </summary>
    [Fact]
    public void AGameRegistersItsPackagesFirstEachAfterThoseItNeeds()
    {
        MetadataReference zest = Image(Run(
            "using Abyss.Core; namespace Acme.Zesty { [AbyssComponent] public partial struct Zest { public float Amount; public static float Most => 0f; } }",
            Package("acme.zest", "Acme.Zesty"),
            "Acme.Zesty",
            library: true).Output);
        MetadataReference demo = Image(Run(
            "using Abyss.Core; namespace Acme.Demo { [AbyssComponent] public partial struct Spin { public float Speed; } }",
            Package("acme.demo", "Acme.Demo", "acme.zest"),
            "Acme.Demo",
            library: true,
            [zest]).Output);
        MetadataReference plain = Image(Run("namespace Plain { public static class Nothing { } }", [], "Plain", library: true).Output);

        (Compilation output, string generated) = Run(Game, new Dictionary<string, string> { ["build_property.AbyssGame"] = "true" }, "Game", library: false, [demo, plain, zest]);

        Assert.Empty(output.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));
        Assert.Contains(
            "        typeof(global::Acme.Zesty.AbyssPackage).Assembly,\n        typeof(global::Acme.Demo.AbyssPackage).Assembly,\n    };",
            generated,
            StringComparison.Ordinal);
        Assert.Contains(
            "        global::Acme.Zesty.AbyssPackage.Register(world);\n        global::Acme.Demo.AbyssPackage.Register(world);\n        global::Anywhere.Register(world);",
            generated,
            StringComparison.Ordinal);
        Assert.Contains("Player.Run(typeof(AbyssGame).Assembly, PackageAssemblies, Register, args)", generated, StringComparison.Ordinal);
        Assert.Contains("Player.RunNative(typeof(AbyssGame).Assembly, PackageAssemblies, Register, argc, argv)", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Plain", generated, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Package(string id, string ns, string needs = "") => new()
    {
        ["build_property.AbyssPackage"] = "true",
        ["build_property.AbyssPackageId"] = id,
        ["build_property.AbyssPackageNeeds"] = needs,
        ["build_property.RootNamespace"] = ns,
    };

    /// <summary>A compilation as an assembly another can reference.</summary>
    private static MetadataReference Image(Compilation compilation)
    {
        using var image = new MemoryStream();
        Microsoft.CodeAnalysis.Emit.EmitResult emitted = compilation.Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static (Compilation Output, string Generated) Run(string source, bool isGame) =>
        Run(source, isGame ? new Dictionary<string, string> { ["build_property.AbyssGame"] = "true" } : [], "GameGeneratorTests", library: false);

    private static (Compilation Output, string Generated) Run(string source, Dictionary<string, string> properties, string name, bool library, IEnumerable<MetadataReference>? more = null)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: name,
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: [.. MetadataReferences, .. more ?? []],
            options: new CSharpCompilationOptions(library ? OutputKind.DynamicallyLinkedLibrary : OutputKind.ConsoleApplication, allowUnsafe: true, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver
            .Create([new ComponentGenerator().AsSourceGenerator(), new SettingsGenerator().AsSourceGenerator(), new GameGenerator().AsSourceGenerator()], optionsProvider: new Options(properties))
            .RunGeneratorsAndUpdateCompilation(compilation, out Compilation output, out _);

        string generated = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString())).ReplaceLineEndings("\n");
        return (output, generated);
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.AbyssComponentAttribute).Assembly;
        _ = typeof(System.Text.Json.JsonElement).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }

    /// <summary>The build properties a project hands its generators, as MSBuild would.</summary>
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
