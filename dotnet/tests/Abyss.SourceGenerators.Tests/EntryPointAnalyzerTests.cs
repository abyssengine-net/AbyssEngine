using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A game whose entry point is not <c>[STAThread]</c> is an error as it is built, rather than a
/// panic of the window library's as its window opens.
/// </summary>
public sealed class EntryPointAnalyzerTests
{
    private const string Said =
        "the game's entry point and not [STAThread]: the game's window opens on its thread, and on Windows a window's drag and drop works only in a single-threaded apartment; ";

    /// <summary>A game's Main without the attribute is said of, at its name, saying to mark it; with it, or with it named in full, nothing is.</summary>
    [Fact]
    public void AGamesMainNotSingleThreadedIsAnError()
    {
        const string code = """
            namespace Acme.Game
            {
                public static class Program
                {
                    public static int Main(string[] args) => args.Length;
                }
            }
            """;

        Diagnostic said = Assert.Single(Analyze(code));
        Assert.Equal(("ABYSS028", DiagnosticSeverity.Error), (said.Id, said.Severity));
        Assert.Equal("'Acme.Game.Program.Main' is " + Said + "mark it [STAThread]", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("Main", code.Substring(said.Location.SourceSpan.Start, said.Location.SourceSpan.Length));

        Assert.Empty(Analyze(code.Replace("public static int Main", "[System.STAThread] public static int Main", StringComparison.Ordinal)));
        Assert.Empty(Analyze("using System; " + code.Replace("public static int Main", "[STAThread] public static int Main", StringComparison.Ordinal)));
    }

    /// <summary>A game written as top-level statements, which can carry no attribute, is told to give itself a Main.</summary>
    [Fact]
    public void AGamesTopLevelStatementsAreToldToBeAMain()
    {
        Diagnostic said = Assert.Single(Analyze("return args.Length;"));
        Assert.StartsWith("Its top-level statements are " + Said + "top-level statements can carry no attribute, so give the game a Main of its own: [STAThread]", said.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>
    /// Only a game with an entry point is held to it: a built game's C# is a library its Rust starts,
    /// on a thread .NET gives no apartment to, and a project that is no game's opens no window here.
    /// </summary>
    [Fact]
    public void OnlyAGamesEntryPointIsHeldToIt()
    {
        const string code = "namespace Acme.Game { public static class Program { public static int Main(string[] args) => 0; } }";

        Assert.Single(Analyze(code));
        Assert.Empty(Analyze(code, library: true));
        Assert.Empty(Analyze(code, isGame: false));
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source, bool isGame = true, bool library = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "EntryPointAnalyzerTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(library ? OutputKind.DynamicallyLinkedLibrary : OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var global = new Dictionary<string, string> { ["build_property.AbyssGame"] = isGame ? "true" : "false" };
        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new EntryPointAnalyzer()], new AnalyzerOptions([], new Options(global)))
            .GetAnalyzerDiagnosticsAsync()
            .GetAwaiter()
            .GetResult();
        return [.. said];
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
