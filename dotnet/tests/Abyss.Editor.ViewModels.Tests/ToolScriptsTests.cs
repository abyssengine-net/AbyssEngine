using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Each script in <c>tools/</c> that names an engine project compiles against it as <c>dotnet run</c>
/// compiles it: an assembly of its own, which sees only what the engine makes public. The Build
/// workflow runs <c>tools/mac-editor.cs</c> on a Mac alone, late in its run.
/// </summary>
public sealed class ToolScriptsTests
{
    // What a file-based program's build puts in scope, as it turns ImplicitUsings on: Microsoft.NET.Sdk's
    // Using items for a C# project (Microsoft.NET.Sdk.CSharp.props).
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    // The runtime's assemblies and the engine's, as this test runs with them: what a script's build compiles
    // against, with the test's own left out so none of its types is in a script's scope.
    private static readonly Lazy<MetadataReference[]> References = new(() =>
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(file => file != typeof(ToolScriptsTests).Assembly.Location)
            .Select(file => MetadataReference.CreateFromFile(file)),
    ]);

    /// <summary>The scripts in <c>tools/</c> that name an engine project with <c>#:project</c>.</summary>
    public static TheoryData<string> Scripts()
    {
        var scripts = new TheoryData<string>();
        foreach (string script in Directory.EnumerateFiles(Path.Combine(Repository(), "tools"), "*.cs").Order(StringComparer.Ordinal))
        {
            if (File.ReadLines(script).Any(line => line.StartsWith("#:project ", StringComparison.Ordinal)))
            {
                scripts.Add(Path.GetFileName(script));
            }
        }

        return scripts;
    }

    [Theory]
    [MemberData(nameof(Scripts))]
    public void AToolScriptCompilesAgainstTheEngine(string script)
    {
        string path = Path.Combine(Repository(), "tools", script);
        string[] lines = File.ReadAllLines(path);

        // Its #: and #! lines are for dotnet run, not C#; each stays a line, so an error keeps its place.
        string source = string.Join('\n', lines.Select(line => line.StartsWith("#:", StringComparison.Ordinal) || line.StartsWith("#!", StringComparison.Ordinal) ? "" : line));
        bool unsafeCode = lines.Any(line => line.Trim() == "#:property AllowUnsafeBlocks=true");
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        CSharpCompilation compilation = CSharpCompilation.Create(
            Path.GetFileNameWithoutExtension(script),
            [CSharpSyntaxTree.ParseText(source, parse, path), CSharpSyntaxTree.ParseText(ImplicitUsings, parse)],
            References.Value,
            new CSharpCompilationOptions(OutputKind.ConsoleApplication, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: unsafeCode));

        string errors = string.Join('\n', compilation.GetDiagnostics()
            .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(diagnostic => $"{script}({diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1}): {diagnostic.Id} {diagnostic.GetMessage()}"));
        Assert.True(errors.Length == 0, errors);
    }

    private static string Repository([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", ".."));
}
