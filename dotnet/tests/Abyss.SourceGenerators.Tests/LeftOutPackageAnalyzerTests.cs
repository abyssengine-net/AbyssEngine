using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// Code that uses a package the Build Profile picked in the editor leaves out is an error as it is written, where the
/// profile's builds would not compile: said once for each name, at the first part of it only the package declares.
/// </summary>
public sealed class LeftOutPackageAnalyzerTests
{
    private const string Store = """
        namespace Acme.Store
        {
            public sealed class Shelf
            {
                public static int Items => 1;
            }

            [System.AttributeUsage(System.AttributeTargets.Class)]
            public sealed class StockedAttribute : System.Attribute
            {
            }

            public static class Counting
            {
                public static int Doubled(this int count) => count * 2;
            }
        }
        """;

    private const string Game = """
        using Acme.Store;

        namespace Acme.Game
        {
            [Stocked]
            public static class Shop
            {
                public static int Full => Acme.Store.Shelf.Items;

                public static int Short => Shelf.Items;

                public static object Made()
                {
                    var shelf = new Shelf();
                    return shelf;
                }

                public static int Twice => 4.Doubled();

        #if STEAM
                public static int Hidden => Shelf.Items;
        #endif

                public static int Own => Mine.Count;
            }

            public static class Mine
            {
                public static int Count => 3;
            }
        }
        """;

    /// <summary>
    /// The using of its namespace, a name in full, a type, a type made, an attribute and an extension method are each
    /// said once, where the name is only the package's; code inside an #if of a symbol the profile lacks, a namespace
    /// the game shares with it, and the game's own code are not.
    /// </summary>
    [Fact]
    public void UsingALeftOutPackageIsAnError()
    {
        IReadOnlyList<Diagnostic> said = Analyze(Game, "Acme.Store=Acme Store|Acme.Other=Other");

        Assert.All(said, diagnostic => Assert.Equal(("ABYSS069", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity)));
        Assert.Equal(["Store", "Stocked", "Store", "Shelf", "Shelf", "Doubled"], said.Select(diagnostic => Game.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)));
        Assert.Equal(
            "Shelf is Acme Store's, which Steam's builds leave out, so they would not compile here: keep it inside an #if of a symbol only the profiles taking Acme Store have, or put Acme Store into Steam's builds in Package Manager",
            said[3].GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>With no package left out, or in the left-out package's own code, nothing is said; one named without a name is said by its assembly.</summary>
    [Fact]
    public void NothingIsSaidWithNoneLeftOut()
    {
        Assert.Empty(Analyze(Game, null));
        Assert.Empty(Analyze(Game, " "));
        Assert.Empty(Analyze(Game, "Acme.Other=Other"));
        Assert.Empty(Analyze(Game, "Acme.Store=Acme Store", assembly: "Acme.Store"));

        // A package named by its assembly alone is said by it.
        IReadOnlyList<Diagnostic> bare = Analyze(Game, " Acme.Store |");
        Assert.Equal(6, bare.Count);
        Assert.StartsWith("Store is Acme.Store's,", bare[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source, string? leftOut, string assembly = "Acme.Game")
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: assembly,
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: [.. MetadataReferences, StoreReference.Value],
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var global = new Dictionary<string, string> { ["build_property.AbyssPickedProfile"] = "Steam" };
        if (leftOut is not null)
        {
            global["build_property.AbyssPickedPackagesLeftOut"] = leftOut;
        }

        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new LeftOutPackageAnalyzer()], new AnalyzerOptions([], new Options(global)))
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
        return [.. said.OrderBy(diagnostic => diagnostic.Location.SourceSpan.Start)];
    }

    /// <summary>The package, compiled into an assembly of its own as a package's project is.</summary>
    private static readonly Lazy<MetadataReference> StoreReference = new(() =>
    {
        CSharpCompilation store = CSharpCompilation.Create(
            "Acme.Store",
            [CSharpSyntaxTree.ParseText(Store)],
            MetadataReferences,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var image = new MemoryStream();
        Assert.True(store.Emit(image).Success);
        return MetadataReference.CreateFromImage(image.ToArray());
    });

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
