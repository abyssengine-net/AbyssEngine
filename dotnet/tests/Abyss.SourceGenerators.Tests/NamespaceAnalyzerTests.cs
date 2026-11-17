using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A game's type outside the game's root namespace is an error as the game is built: its components
/// are named in full, so that a package's of the same name is never taken for one of the game's.
/// </summary>
public sealed class NamespaceAnalyzerTests
{
    /// <summary>
    /// A type in the root namespace or one inside it is said nothing of; one in another namespace,
    /// one that only starts with the root's name, and one in no namespace each are, at its name; a
    /// type inside another is its outer type's, and said of once.
    /// </summary>
    [Fact]
    public void AGamesTypeOutsideItsNamespaceIsAnError()
    {
        const string code = """
            namespace Acme.Game
            {
                public struct Wobble { }

                public class Outer
                {
                    public struct Inner { }
                }
            }

            namespace Acme.Game.Enemies
            {
                public struct Bat { }
            }

            namespace Acme.GameExtras
            {
                public struct Hat { }
            }

            namespace Other
            {
                public enum Mood { Glad }

                public class Outside
                {
                    public struct Within { }
                }
            }

            public delegate void Loose();
            """;

        IReadOnlyList<Diagnostic> said = Analyze(code, "Acme.Game");

        Assert.All(said, diagnostic => Assert.Equal(("ABYSS027", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity)));
        Assert.Equal(
            [
                "'Hat' is in Acme.GameExtras; a game's types are in its namespace, Acme.Game, or one inside it, so that none is taken for another's of the same name",
                "'Mood' is in Other; a game's types are in its namespace, Acme.Game, or one inside it, so that none is taken for another's of the same name",
                "'Outside' is in Other; a game's types are in its namespace, Acme.Game, or one inside it, so that none is taken for another's of the same name",
                "'Loose' is in the global namespace; a game's types are in its namespace, Acme.Game, or one inside it, so that none is taken for another's of the same name",
            ],
            said.Select(diagnostic => diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture)));
        Assert.Equal(["Hat", "Mood", "Outside", "Loose"], said.Select(diagnostic => code.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)));
    }

    /// <summary>Only a game is held to its namespace, and only one that says what its namespace is.</summary>
    [Fact]
    public void OnlyAGameWithARootNamespaceIsHeldToIt()
    {
        const string code = "namespace Other { public struct Hat { } }";

        Assert.Single(Analyze(code, "Acme.Game"));
        Assert.Single(Analyze(code, " Acme.Game "));
        Assert.Empty(Analyze("namespace Acme.Game { public struct Hat { } }", " Acme.Game "));
        Assert.Empty(Analyze(code, "Acme.Game", isGame: false));
        Assert.Empty(Analyze(code, root: null));
        Assert.Empty(Analyze(code, " "));
        Assert.Empty(Analyze(code, "Other"));
    }

    /// <summary>
    /// A package is held to its own namespace as a game is to the game's, and says it is a
    /// package's; one that is neither a game nor a package is held to nothing.
    /// </summary>
    [Fact]
    public void APackagesTypeOutsideItsNamespaceIsAnError()
    {
        const string code = "namespace Acme.Demo.Rocks { public struct Pebble { } } namespace Acme.Other { public struct Hat { } }";

        Diagnostic said = Assert.Single(Analyze(code, "Acme.Demo", isGame: false, isPackage: true));
        Assert.Equal(
            "'Hat' is in Acme.Other; a package's types are in its namespace, Acme.Demo, or one inside it, so that none is taken for another's of the same name",
            said.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Empty(Analyze(code, "Acme.Demo", isGame: false, isPackage: false));
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source, string? root, bool isGame = true, bool isPackage = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "NamespaceAnalyzerTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var global = new Dictionary<string, string> { ["build_property.AbyssGame"] = isGame ? "true" : "false" };
        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
        }

        if (root is not null)
        {
            global["build_property.RootNamespace"] = root;
        }

        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new NamespaceAnalyzer()], new AnalyzerOptions([], new Options(global)))
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
        return [.. said.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)];
    }

    private static readonly MetadataReference[] MetadataReferences =
    [
        .. AppDomain.CurrentDomain
            .GetAssemblies()
            .Where(assembly => !assembly.IsDynamic && assembly.Location.Length > 0)
            .Select(assembly => MetadataReference.CreateFromFile(assembly.Location)),
    ];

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
