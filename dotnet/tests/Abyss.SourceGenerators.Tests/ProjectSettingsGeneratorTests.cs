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
