using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Abyss.SourceGenerators;

/// <summary>
/// Says where code uses a package the Build Profile picked in the editor leaves out of its builds
/// (<see cref="Diagnostics.LeftOutPackage"/>): such a build would not compile, as the package is not in it, so it
/// is said as the code is written, by the editor's own compile and a code editor alike, rather than minutes into a
/// build. The package stays referenced, so the editor keeps its components and its settings.
/// </summary>
/// <remarks>
/// <para>
/// The packages come from the MSBuild file the editor keeps in the game's cache for the picked profile:
/// <see cref="PackagesProperty"/>, each package's assembly and its name - <c>Abyss.Purchases.GooglePlay=Purchases:
/// Google Play</c> - apart by <c>|</c>, and <see cref="ProfileProperty"/>, the profile's name. A build of a profile
/// gives none (<c>Abyss.Game.targets</c>): its packages left out are not referenced at all.
/// </para>
/// <para>
/// A namespace, type or member that is only a left-out package's is said once, at the first such part of a dotted
/// name: <c>Abyss.Purchases.GooglePlay.GooglePlaySettings</c> at <c>GooglePlay</c>. Code inside an <c>#if</c> of a
/// symbol the profile lacks is not compiled, so not looked at; and a left-out package's own code is not held to it.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LeftOutPackageAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The packages the picked profile leaves out, each <c>assembly=name</c>, apart by <c>|</c>.</summary>
    internal const string PackagesProperty = "build_property.AbyssPickedPackagesLeftOut";

    /// <summary>The picked profile's name.</summary>
    internal const string ProfileProperty = "build_property.AbyssPickedProfile";

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Diagnostics.LeftOutPackage);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(static start =>
        {
            var options = start.Options.AnalyzerConfigOptionsProvider.GlobalOptions;
            if (!options.TryGetValue(PackagesProperty, out string? listed) || ParseList(listed) is not { Count: > 0 } leftOut)
            {
                return;
            }

            if (start.Compilation.AssemblyName is { } own && leftOut.ContainsKey(own))
            {
                return;
            }

            string profile = options.TryGetValue(ProfileProperty, out string? named) && named.Trim().Length > 0 ? named.Trim() : "the picked profile";
            start.RegisterSyntaxNodeAction(node => Check(node, leftOut, profile), SyntaxKind.IdentifierName, SyntaxKind.GenericName);
        });
    }

    /// <summary>The packages a list names, by their assembly, each with its name; empty for none.</summary>
    internal static Dictionary<string, string> ParseList(string? listed)
    {
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string entry in (listed ?? string.Empty).Split('|'))
        {
            int equals = entry.IndexOf('=');
            string assembly = (equals < 0 ? entry : entry.Substring(0, equals)).Trim();
            if (assembly.Length > 0)
            {
                packages[assembly] = equals < 0 || entry.Substring(equals + 1).Trim().Length == 0 ? assembly : entry.Substring(equals + 1).Trim();
            }
        }

        return packages;
    }

    private static void Check(SyntaxNodeAnalysisContext context, Dictionary<string, string> leftOut, string profile)
    {
        var name = (SimpleNameSyntax)context.Node;
        if (name is IdentifierNameSyntax { IsVar: true })
        {
            return;
        }

        if (SymbolOf(context.SemanticModel, name, context.CancellationToken) is not { } symbol || PackageOf(symbol, leftOut) is not { } package)
        {
            return;
        }

        // Once for a dotted name: not where the part before it is already a left-out package's.
        if (Before(name) is { } before
            && SymbolOf(context.SemanticModel, before, context.CancellationToken) is { } first
            && PackageOf(first, leftOut) is not null)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Diagnostics.LeftOutPackage, name.GetLocation(), symbol.Name, package, profile));
    }

    /// <summary>What a name is the last part of, <c>Acme.Store</c> for <c>Acme.Store.Shelf</c>; null for a name that is first.</summary>
    private static ExpressionSyntax? Before(SimpleNameSyntax name) => name.Parent switch
    {
        QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
        MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
        _ => null,
    };

    private static ISymbol? SymbolOf(SemanticModel model, SyntaxNode node, CancellationToken stop)
    {
        SymbolInfo info = model.GetSymbolInfo(node, stop);
        return info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
    }

    /// <summary>The name of the left-out package <paramref name="symbol"/> is only of; null for any other's.</summary>
    private static string? PackageOf(ISymbol symbol, Dictionary<string, string> leftOut)
    {
        if (symbol is INamespaceSymbol space)
        {
            // A namespace only a left-out package declares: one the game or a kept assembly also declares is theirs too.
            ImmutableArray<INamespaceSymbol> parts = space.ConstituentNamespaces.IsDefaultOrEmpty ? ImmutableArray.Create(space) : space.ConstituentNamespaces;
            string? only = null;
            foreach (INamespaceSymbol part in parts)
            {
                if (part.ContainingAssembly?.Name is not { } assembly || !leftOut.TryGetValue(assembly, out string? package))
                {
                    return null;
                }

                only ??= package;
            }

            return only;
        }

        ISymbol declared = symbol is IMethodSymbol { ReducedFrom: { } extension } ? extension : symbol.OriginalDefinition;
        return declared.ContainingAssembly?.Name is { } of && leftOut.TryGetValue(of, out string? name) ? name : null;
    }
}
