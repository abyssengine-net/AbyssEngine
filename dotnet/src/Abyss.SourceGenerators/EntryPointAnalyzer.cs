using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators;

/// <summary>
/// Refuses a game whose entry point is not marked <c>[STAThread]</c>
/// (<see cref="Diagnostics.MainNotSingleThreaded"/>), which would build and then fail as its window
/// opened, with the window library's panic and nothing to say what it meant.
/// </summary>
/// <remarks>
/// A game's project only, as <c>AbyssGame</c> says, and only where it has an entry point: a built
/// game's C# is a library its executable's Rust starts, on a thread of Rust's that .NET gives no
/// apartment to. Top-level statements can carry no attribute, so a game written with them is told
/// to give itself a <c>Main</c>.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class EntryPointAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.MainNotSingleThreaded);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationAction(static compilation =>
        {
            if (Projects.KindOf(compilation.Options.AnalyzerConfigOptionsProvider.GlobalOptions) != ProjectKind.Game
                || compilation.Compilation.GetEntryPoint(compilation.CancellationToken) is not { } main
                || main.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "System.STAThreadAttribute"))
            {
                return;
            }

            // The method the compiler makes of top-level statements, <Main>$, a name no code can write.
            bool statements = main.Name.StartsWith("<", System.StringComparison.Ordinal);
            compilation.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.MainNotSingleThreaded,
                main.Locations.FirstOrDefault(location => location.IsInSource) ?? Location.None,
                statements ? "Its top-level statements are" : $"'{main.ContainingType.ToDisplayString()}.{main.Name}' is",
                statements
                    ? "top-level statements can carry no attribute, so give the game a Main of its own: [STAThread] public static int Main(string[] args) => AbyssGame.Run(args);"
                    : "mark it [STAThread]"));
        });
    }
}
