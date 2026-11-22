using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators.Tests;

/// <summary>
/// A game's code blocking on a task is an error as the game is built: on the engine thread, a task that resumes
/// there never finishes while the thread waits for it, and the game freezes.
/// </summary>
public sealed class BlockingWaitAnalyzerTests
{
    private const string Code = """
        using System.Threading;
        using System.Threading.Tasks;

        namespace Acme.Game
        {
            public static class Loading
            {
                public static async Task<int> CountAsync() { await Task.Yield(); return 1; }

                public static async Task Waits(Task<int> counted, Task done, ValueTask<int> soon)
                {
                    int a = counted.Result;
                    done.Wait();
                    done.Wait(100);
                    int b = CountAsync().GetAwaiter().GetResult();
                    done.ConfigureAwait(false).GetAwaiter().GetResult();
                    int c = soon.Result;
                    Task.WaitAll(done, counted);
                    Task.WaitAny(done);

                    int fine = await counted;
                    await done;
                    bool finished = counted.IsCompleted;
                    int elsewhere = await Task.Run(() => CountAsync().Result);
                    _ = Task.Factory.StartNew(() => done.Wait());
                    ThreadPool.QueueUserWorkItem(_ => done.Wait());
                    new Thread(() => done.Wait()).Start();
                    _ = Task.Run(() => { System.Func<int> later = () => counted.Result; return later(); });
                }
            }
        }
        """;

    /// <summary>
    /// <c>.Result</c>, <c>.Wait()</c>, <c>GetAwaiter().GetResult()</c>, <c>Task.WaitAll</c> and <c>Task.WaitAny</c>
    /// are each said, at the call; an await is not, nor what a lambda handed to another thread blocks on.
    /// </summary>
    [Fact]
    public void BlockingOnATaskIsAnError()
    {
        IReadOnlyList<Diagnostic> said = Analyze(Code);

        Assert.All(said, diagnostic => Assert.Equal(("ABYSS044", DiagnosticSeverity.Error), (diagnostic.Id, diagnostic.Severity)));
        Assert.Equal(
            [
                "counted.Result",
                "done.Wait()",
                "done.Wait(100)",
                "CountAsync().GetAwaiter().GetResult()",
                "done.ConfigureAwait(false).GetAwaiter().GetResult()",
                "soon.Result",
                "Task.WaitAll(done, counted)",
                "Task.WaitAny(done)",
            ],
            said.Select(diagnostic => Code.Substring(diagnostic.Location.SourceSpan.Start, diagnostic.Location.SourceSpan.Length)));
        Assert.Equal(
            ".Result blocks the engine thread until the task finishes, and a task that resumes on the engine thread then never does: the game freezes; await the task instead, which costs nothing once it has finished",
            said[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture));
        Assert.StartsWith("GetAwaiter().GetResult() blocks", said[3].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.StartsWith("Task.WaitAll blocks", said[6].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <summary>A package is held to it as a game is; code that is neither, the engine's own and a test's, is not.</summary>
    [Fact]
    public void OnlyAGameOrAPackageIsHeldToIt()
    {
        Assert.Equal(8, Analyze(Code, isGame: false, isPackage: true).Count);
        Assert.Empty(Analyze(Code, isGame: false));
    }

    private static IReadOnlyList<Diagnostic> Analyze(string source, bool isGame = true, bool isPackage = false)
    {
        CSharpCompilation compilation = CSharpCompilation.Create(
            assemblyName: "BlockingWaitAnalyzerTests",
            syntaxTrees: [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            references: MetadataReferences,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error));

        var global = new Dictionary<string, string> { ["build_property.AbyssGame"] = isGame ? "true" : "false" };
        if (isPackage)
        {
            global["build_property.AbyssPackage"] = "true";
        }

        ImmutableArray<Diagnostic> said = compilation
            .WithAnalyzers([new BlockingWaitAnalyzer()], new AnalyzerOptions([], new Options(global)))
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
