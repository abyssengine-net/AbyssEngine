using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A struct marked <c>[ProjectSettings]</c>, described as a component is and registered as the
/// project's settings, by its title and the file it makes or names; the engine's own pages and
/// files, and assets, refused. And a mask and a matrix of the layers, wherever they are, hinted as
/// such.
/// </summary>
public sealed class ProjectSettingsGeneratorTests
{
    /// <summary>
    /// Settings are described as a component is, and their <c>Register</c> registers them as settings,
    /// by their full name, their title and the file the title makes; one that names its file keeps it.
    /// A mask of the layers is one number hinted as a mask, and which layers meet which 32 hinted as a
    /// matrix. The whole compiles.
    /// </summary>
    [Fact]
    public void SettingsAreDescribedAndRegisteredByTheirTitleAndFile()
    {
        const string source = """
            using System.Numerics;
            using Abyss.Core;

            namespace Space.Game;

            [ProjectSettings("Game Rules!")]
            public partial struct Rules
            {
                public Vector2 Gravity = new(0f, -9.81f);
                [Range(1, 16)] public int Steps = 4;
                public LayerMask Ground = LayerMask.Everything;
                public LayerMatrix Meets = LayerMatrix.All;
            }

            [ProjectSettings("Extras", File = "kept")]
            public partial struct Extras { public float Volume; public PrefabRef Spawned; public FixedText64 Greeting; }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("public static global::Abyss.Core.ResourceType<Rules> Register(global::Abyss.Core.World world, string? name = null) =>", generated, StringComparison.Ordinal);
        Assert.Contains("world.RegisterSettings<Rules>(AbyssFields, AbyssHints, name ?? \"Space.Game.Rules\", \"Game Rules!\", \"game-rules\", new Rules());", generated, StringComparison.Ordinal);
        Assert.Contains("world.RegisterSettings<Extras>(AbyssFields, AbyssHints, name ?? \"Space.Game.Extras\", \"Extras\", \"kept\", new Extras());", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.FieldKind.U32, 32)", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Ground\") { LayerMask = true },", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Meets\") { LayerMatrix = true },", generated, StringComparison.Ordinal);
        Assert.Contains("public Rules()", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Spawned\") { Asset = global::Abyss.Core.FieldAsset.Prefab },", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Greeting\") { Text = true },", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.FieldKind.U8, 64)", generated, StringComparison.Ordinal);
    }

    /// <summary>A component holds a mask of the layers as one number, hinted as a mask, which the inspector shows as the layers to tick.</summary>
    [Fact]
    public void AComponentsLayerMaskIsHintedAsOne()
    {
        const string source = """
            using Abyss.Core;
            [AbyssComponent]
            public partial struct Sensor { public LayerMask Sees; public float Range; }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("new(\"Sees\", ", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.FieldKind.U32, 1)", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Sees\") { LayerMask = true },", generated, StringComparison.Ordinal);
    }

    /// <summary>The engine's own pages and files, and a file that is no file's name, are each refused where the struct is.</summary>
    [Theory]
    [InlineData("""[ProjectSettings("Time")] public partial struct S { public float A; }""", "ABYSS030")]
    [InlineData("""[ProjectSettings("Clock", File = "time")] public partial struct S { public float A; }""", "ABYSS030")]
    [InlineData("""[ProjectSettings("Clock", File = "Bad Name")] public partial struct S { public float A; }""", "ABYSS030")]
    [InlineData("""[ProjectSettings("!!")] public partial struct S { public float A; }""", "ABYSS030")]
    public void WhatCannotBeSettingsIsRefused(string declared, string id)
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("using Abyss.Core;\n" + declared);
        Diagnostic said = Assert.Single(diagnostics, diagnostic => diagnostic.Id == "ABYSS030");
        Assert.Equal((id, DiagnosticSeverity.Error), (said.Id, said.Severity));
    }

    /// <summary>
    /// Settings under another's page are registered under its file, and kept in a file after it: the
    /// page above's own where it names one, and a page under a page under it after both. The whole
    /// compiles.
    /// </summary>
    [Fact]
    public void SettingsUnderAnothersPageAreRegisteredUnderItsFile()
    {
        const string source = """
            using Abyss.Core;

            namespace Space.Game;

            [ProjectSettings("Shop", File = "store")]
            public partial struct Shop { public float A; }

            [ProjectSettings("Google Play", Parent = typeof(Shop))]
            public partial struct GooglePlay { public float B; }

            [ProjectSettings("Testing Track", Parent = typeof(GooglePlay))]
            public partial struct Track { public float C; }

            [ProjectSettings("Kept", Parent = typeof(Shop), File = "own")]
            public partial struct Kept { public float D; }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("world.RegisterSettings<Shop>(AbyssFields, AbyssHints, name ?? \"Space.Game.Shop\", \"Shop\", \"store\", new Shop());", generated, StringComparison.Ordinal);
        Assert.Contains("\"Google Play\", \"store-google-play\", new GooglePlay(), parent: \"store\");", generated, StringComparison.Ordinal);
        Assert.Contains("\"Testing Track\", \"store-google-play-testing-track\", new Track(), parent: \"store-google-play\");", generated, StringComparison.Ordinal);
        Assert.Contains("\"Kept\", \"own\", new Kept(), parent: \"store\");", generated, StringComparison.Ordinal);
    }

    /// <summary>A package's settings, read from its assembly, have a game's or another package's under their page.</summary>
    [Fact]
    public void SettingsAreUnderAPackagesPage()
    {
        CSharpCompilation package = CSharpCompilation.Create(
            assemblyName: "Acme.Shop",
            syntaxTrees: [CSharpSyntaxTree.ParseText("""
                using Abyss.Core;
                namespace Acme.Shop;
                [ProjectSettings("Purchases")]
                public partial struct PurchasesSettings { public float A; }
                """, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        using var image = new MemoryStream();
        Assert.True(package.Emit(image).Success);

        CSharpCompilation game = Compilation("""
            using Abyss.Core;
            [ProjectSettings("Google Play", Parent = typeof(Acme.Shop.PurchasesSettings))]
            public partial struct GooglePlay { public float B; }
            """).AddReferences(MetadataReference.CreateFromImage(image.ToArray()));
        GeneratorDriver driver = CSharpGeneratorDriver.Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(game, out _, out ImmutableArray<Diagnostic> diagnostics);

        Assert.Empty(diagnostics);
        string generated = string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString()));
        Assert.Contains("\"Google Play\", \"purchases-google-play\", new GooglePlay(), parent: \"purchases\");", generated, StringComparison.Ordinal);
    }

    /// <summary>A Parent that is no settings, settings under their own page, and pages that lead back to one under them are each refused.</summary>
    [Theory]
    [InlineData("""public sealed class Helper { } [ProjectSettings("S", Parent = typeof(Helper))] public partial struct S { public float A; }""", 1)]
    [InlineData("""[ProjectSettings("S", Parent = typeof(S))] public partial struct S { public float A; }""", 1)]
    [InlineData("""[ProjectSettings("A", Parent = typeof(B))] public partial struct A { public float X; } [ProjectSettings("B", Parent = typeof(A))] public partial struct B { public float Y; }""", 2)]
    public void AParentThatCannotBeUsedIsRefused(string declared, int refused)
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("using Abyss.Core;\n" + declared);
        Assert.Equal(refused, diagnostics.Count(diagnostic => diagnostic.Id == "ABYSS054" && diagnostic.Severity == DiagnosticSeverity.Error));
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string Source) Run(string source)
    {
        CSharpCompilation compilation = Compilation(source);
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out _, out ImmutableArray<Diagnostic> diagnostics);

        return (diagnostics, string.Join("\n", driver.GetRunResult().GeneratedTrees.Select(tree => tree.GetText().ToString())));
    }

    /// <summary>What the compiler says about the source with the generator's output added to it.</summary>
    private static List<Diagnostic> Errors(string source)
    {
        CSharpGeneratorDriver
            .Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(Compilation(source), out Compilation output, out _);

        return [.. output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error)];
    }

    private static CSharpCompilation Compilation(string source) => CSharpCompilation.Create(
        assemblyName: "ProjectSettingsGeneratorTests",
        syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
        references: MetadataReferences,
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.ProjectSettingsAttribute).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
