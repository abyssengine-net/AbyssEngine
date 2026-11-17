using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A resource holding a <c>SharedText</c> is an error where it is registered: a resource has no
/// table of its fields, so the engine would let its text go and it would read as gone.
/// </summary>
public sealed class ResourceTextAnalyzerTests
{
    private const string Resources = """
        using Abyss.Core;

        namespace Game;

        public struct Speech { public int Speaker; public SharedText Said; }

        public struct Dialogue { public float Pace; public Speech Current; }

        public struct Score { public int Lives; public FixedText64 Name; }

        public static class Setup
        {
            public static void Build(World world)
            {
                world.RegisterResource<Score>();
                world.RegisterResource<Dialogue>();
            }
        }
        """;

    /// <summary>A resource whose struct holds a text, deep in a struct of its own, is said of where it is registered; one that holds none is not.</summary>
    [Fact]
    public void AResourceHoldingATextIsAnError()
    {
        Diagnostic said = Assert.Single(Analyze(Resources));
        Assert.Equal(("ABYSS041", DiagnosticSeverity.Error), (said.Id, said.Severity));
        Assert.Equal("'Current.Said' in Dialogue is a SharedText, which only a component or a list holds; hold its text in a FixedText64", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("world.RegisterResource<Dialogue>()", Resources.Substring(said.Location.SourceSpan.Start, said.Location.SourceSpan.Length));
    }

    /// <summary>A text in an auto-property is named by the property, and a method of that name on another type is not the world's.</summary>
    [Fact]
    public void ATextIsNamedAsItIsWritten()
    {
        const string code = """
            using Abyss.Core;

            namespace Game;

            public struct Title { public SharedText Shown { get; set; } }

            public sealed class Elsewhere { public void RegisterResource<T>() where T : unmanaged { } }

            public static class Setup
            {
                public static void Build(World world, Elsewhere other)
                {
                    other.RegisterResource<Title>();
                    world.RegisterResource<Title>("Heading");
                }
            }
            """;

        Diagnostic said = Assert.Single(Analyze(code));
        Assert.StartsWith("'Shown' in Title is a SharedText", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "ResourceTextAnalyzerTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new ResourceTextAnalyzer()])
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
        return [.. said];
    }

    private static readonly MetadataReference[] MetadataReferences = BuildReferences();

    private static MetadataReference[] BuildReferences()
    {
        _ = typeof(Abyss.Core.SharedText).Assembly;

        return [.. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location))];
    }
}
