using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.SourceGenerators.Tests;

/// <summary>A struct marked <c>[WindowState]</c>, described as a component is and registered as an editor window's state.</summary>
public sealed class WindowStateGeneratorTests
{
    /// <summary>
    /// A window's state is described as a component is, its hints with it, and its <c>Register</c>
    /// registers it as a window's state by its full name, starting as its initializers say; the whole
    /// compiles.
    /// </summary>
    [Fact]
    public void AWindowsStateIsDescribedAndRegisteredAsOne()
    {
        const string source = """
            using Abyss.Core;

            namespace Space.Tools;

            [WindowState]
            public partial struct LevelCheck
            {
                [Tooltip("The widest gap the knight jumps, in units.")]
                public float MaxGap = 4f;
                public bool IncludePrefabs = true;
            }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("public static global::Abyss.Core.ComponentType<LevelCheck> Register(global::Abyss.Core.World world, string? name = null) =>", generated, StringComparison.Ordinal);
        Assert.Contains("world.RegisterWindowState<LevelCheck>(AbyssFields, AbyssHints, name ?? \"Space.Tools.LevelCheck\", new LevelCheck());", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"MaxGap\", ", generated, StringComparison.Ordinal);
        Assert.Contains("Tooltip = \"The widest gap the knight jumps, in units.\"", generated, StringComparison.Ordinal);
        Assert.Contains("public LevelCheck()", generated, StringComparison.Ordinal);
    }

    /// <summary>An importer's settings are described as a component's are, and registered as such; the whole compiles.</summary>
    [Fact]
    public void AnImportersSettingsAreDescribedAndRegisteredAsSuch()
    {
        const string source = """
            using Abyss.Core;

            namespace Space.Fonts;

            [ImportSettings]
            public partial struct FontSettings
            {
                [Tooltip("Which letters are tinted.")]
                public bool TintAll = false;
                public int Spacing = 1;
            }
            """;

        (ImmutableArray<Diagnostic> diagnostics, string generated) = Run(source);
        Assert.Empty(diagnostics);
        Assert.Empty(Errors(source));
        Assert.Contains("world.RegisterImportSettings<FontSettings>(AbyssFields, AbyssHints, name ?? \"Space.Fonts.FontSettings\", new FontSettings());", generated, StringComparison.Ordinal);
        Assert.Contains("new(\"Spacing\", ", generated, StringComparison.Ordinal);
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
        assemblyName: "WindowStateGeneratorTests",
        syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
        references: MetadataReferences,
        options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.WindowStateAttribute).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
