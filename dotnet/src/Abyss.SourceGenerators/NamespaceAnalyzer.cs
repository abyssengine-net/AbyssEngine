using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators;

/// <summary>
/// Refuses a game's type outside the game's root namespace, and a package's outside the package's
/// (<see cref="Diagnostics.OutsideRootNamespace"/>): their components are named in full,
/// <c>Abyss.Orbit.Wobble</c>, so that a package's of the same name is never taken for one of the
/// game's, which only holds while each is in its own namespace.
/// </summary>
/// <remarks>
/// A game's project and a package's only, as <c>AbyssGame</c> and <c>AbyssPackage</c> say, by its
/// <c>RootNamespace</c>: what the SDK starts a new file's namespace at, and what the project the
/// engine writes for a package says its namespace is. A type inside another is its outer type's, and what a
/// generator writes, and a game's top-level statements, are not the game's to place.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NamespaceAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.OutsideRootNamespace);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            ProjectKind kind = Projects.KindOf(options);
            if (kind == ProjectKind.Other || Projects.NamespaceOf(options) is not { } within)
            {
                return;
            }

            string whose = kind == ProjectKind.Game ? "a game's" : "a package's";
            start.RegisterSymbolAction(symbol => Check(symbol, within, whose), SymbolKind.NamedType);
        });
    }

    private static void Check(SymbolAnalysisContext context, string root, string whose)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (type.ContainingType is not null || type.IsImplicitlyDeclared)
        {
            return;
        }

        string space = type.ContainingNamespace is { IsGlobalNamespace: false } ns ? ns.ToDisplayString() : string.Empty;
        if (space == root || space.StartsWith(root + ".", StringComparison.Ordinal))
        {
            return;
        }

        if (type.Locations.FirstOrDefault(location => location.IsInSource) is { } at)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Diagnostics.OutsideRootNamespace,
                at,
                type.Name,
                space.Length == 0 ? "the global namespace" : space,
                root,
                whose));
        }
    }
}
