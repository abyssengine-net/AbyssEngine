using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A struct marked <c>[DataAsset]</c>, described as a component is and registered as a kind of data
/// asset by its title and menu; a reference to one, <c>AssetRef&lt;T&gt;</c>, hinted with the kind it
/// takes; a kind with no title, and a reference to a struct that is no kind, refused.
/// </summary>
public sealed class DataAssetGeneratorTests
{
    /// <summary>A kind is registered by its full name, title and menu; a reference to one is two whole numbers hinted with its kind; text is its room. The whole compiles.</summary>
    [Fact]
    public void AKindIsRegisteredAndAReferenceHintedWithIt()
    {
        const string source = """
            using Abyss.Core;

            namespace Space.Game;

            [DataAsset("Physics Material 2D", Menu = "Physics 2D")]
            public partial struct Material2D
            {
                [Range(0, 1)] public float Friction = 0.4f;
                public FixedText64 Note;
                public AssetRef<Material2D> Fallback;
            }

            [DataAsset("Loot")]
            public partial struct Loot { public int Gold; }

            [AbyssComponent]
            public partial struct Body { public AssetRef<Material2D> Material; }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("world.RegisterDataAsset<Material2D>(AbyssFields, AbyssHints, name ?? \"Space.Game.Material2D\", \"Physics Material 2D\", \"Physics 2D\", new Material2D());", generated, StringComparison.Ordinal);
        Assert.Contains("world.RegisterDataAsset<Loot>(AbyssFields, AbyssHints, name ?? \"Space.Game.Loot\", \"Loot\", \"\", new Loot());", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Material\") { Asset = global::Abyss.Core.FieldAsset.Data, DataType = \"Space.Game.Material2D\" },", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Fallback\") { Asset = global::Abyss.Core.FieldAsset.Data, DataType = \"Space.Game.Material2D\" },", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Note\") { Text = true },", generated, StringComparison.Ordinal);
        Assert.Contains("global::Abyss.Core.FieldKind.U8, 64)", generated, StringComparison.Ordinal);
    }

    /// <summary>A kind with no title, and a reference to a struct that is no kind, are each refused where they are.</summary>
    [Theory]
    [InlineData("""[DataAsset(" ")] public partial struct S { public int A; }""", "ABYSS031")]
    [InlineData("""public struct Plain { public int A; } [AbyssComponent] public partial struct S { public AssetRef<Plain> A; }""", "ABYSS032")]
    public void WhatIsNoKindIsRefused(string declared, string id)
    {
        (ImmutableArray<Diagnostic> diagnostics, _) = Run("using Abyss.Core;\n" + declared);
        Diagnostic said = Assert.Single(diagnostics, diagnostic => diagnostic.Id is "ABYSS031" or "ABYSS032");
        Assert.Equal((id, DiagnosticSeverity.Error), (said.Id, said.Severity));
    }

    private static (ImmutableArray<Diagnostic> Diagnostics, string Source) Run(string source)
    {
        GeneratorDriver driver = CSharpGeneratorDriver
            .Create(new ComponentGenerator())
            .RunGeneratorsAndUpdateCompilation(Compilation(source), out _, out ImmutableArray<Diagnostic> diagnostics);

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
        assemblyName: "DataAssetGeneratorTests",
        syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
        references: MetadataReferences,
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.DataAssetAttribute).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
