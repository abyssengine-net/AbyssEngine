using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes <c>AbyssGame</c> into a game (every component it and its packages declare registered in one
/// call, and the player's two entry points), and <c>AbyssPackage</c> into a package.
/// </summary>
/// <remarks>
/// <para>
/// It runs only for a game, a project with <c>AbyssGame</c> true (which
/// <c>dotnet/build/Abyss.Game.targets</c> sets for every project importing it), or a package, one with
/// <c>AbyssPackage</c> (which the engine's generated package projects set). A component library or a
/// test gets nothing.
/// </para>
/// <para>
/// A package registers what it declares in a public <c>AbyssPackage</c> in its namespace, and its
/// assembly says so (<c>Abyss.Core.AbyssPackageAttribute</c>) with its id and its dependencies' ids. A
/// game's <c>AbyssGame</c> registers each referenced package first, each after its dependencies, and
/// lists their assemblies, whose plugins the player builds before the game's.
/// </para>
/// <para>
/// Every component is named in code, not found by reflection as the editor finds them: a built game
/// is compiled ahead of time and trimmed, and trimming removes what only reflection reaches, so each
/// <c>Register</c> is kept because it is called.
/// </para>
/// <para>
/// The entry points are <c>Run</c>, a one-line <c>Main</c> for playing from the game's folders, and
/// <c>abyss_game_main</c>, a native entry point a built game's executable calls from Rust's
/// <c>main</c> (see <c>abyss-player</c>). Both hand over to <c>Abyss.Core.Player</c>.
/// </para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class GameGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Abyss.Core.AbyssComponentAttribute";
    private const string ListAttributeName = "Abyss.Core.AbyssListAttribute";
    private const string EventAttributeName = "Abyss.Core.AnimationEventAttribute";
    private const string SettingsAttributeName = "Abyss.Core.ProjectSettingsAttribute";
    private const string DataAttributeName = "Abyss.Core.DataAssetAttribute";
    private const string WindowStateAttributeName = "Abyss.Core.WindowStateAttribute";
    private const string ImportSettingsAttributeName = "Abyss.Core.ImportSettingsAttribute";
    private const string ImportsAttributeName = "Abyss.Core.ImportsAttribute";
    private const string FileImporterName = "Abyss.Core.FileImporter";

    private const string PackageAttributeName = "Abyss.Core.AbyssPackageAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(ProjectKind Kind, string? Namespace, string? Id, string Needs)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            (Projects.KindOf(options.GlobalOptions), Projects.NamespaceOf(options.GlobalOptions), Projects.PackageIdOf(options.GlobalOptions), Projects.PackageNeedsOf(options.GlobalOptions)));

        // The registrars of the packages a game references, each after the packages it needs, joined by
        // semicolons: a string, so the step is cached until they change.
        IncrementalValueProvider<string> packages = context.CompilationProvider.Select(static (compilation, _) => string.Join(";", PackagesOf(compilation)));

        IncrementalValueProvider<ImmutableArray<string>> components = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();

        // Its lists, registered as its components are.
        IncrementalValueProvider<ImmutableArray<string>> lists = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ListAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();

        // A game's animation events, registered beside its components.
        IncrementalValueProvider<ImmutableArray<string>> events = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                EventAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();

        // And its project's settings: a struct's a resource from the moment they are registered, a class's read by C#.
        IncrementalValueProvider<ImmutableArray<string>> settings = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                SettingsAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax or ClassDeclarationSyntax or RecordDeclarationSyntax,
                transform: static (ctx, _) => ctx.TargetSymbol is INamedTypeSymbol { TypeKind: TypeKind.Class } settingsClass
                    ? ReachableClass(settingsClass)
                    : Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();
        // And its kinds of data asset.
        IncrementalValueProvider<ImmutableArray<string>> kinds = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                DataAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();
        // And its editor windows' states.
        IncrementalValueProvider<ImmutableArray<string>> states = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                WindowStateAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();
        // And its importers' settings.
        IncrementalValueProvider<ImmutableArray<string>> importSettings = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ImportSettingsAttributeName,
                predicate: static (node, _) => node is StructDeclarationSyntax,
                transform: static (ctx, _) => Reachable(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();
        IncrementalValueProvider<ImmutableArray<string>> raised = events.Combine(settings).Combine(kinds).Combine(states).Combine(importSettings)
            .Select(static (all, _) => all.Left.Left.Left.Left.AddRange(all.Left.Left.Left.Right).AddRange(all.Left.Left.Right).AddRange(all.Left.Right).AddRange(all.Right));

        // And its importers of files, which the editor alone registers, by a plugin of their own.
        IncrementalValueProvider<ImmutableArray<string>> importers = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                ImportsAttributeName,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, _) => Importer(ctx.TargetSymbol))
            .Where(static name => name is not null)
            .Select(static (name, _) => name!)
            .Collect();

        IncrementalValueProvider<ImmutableArray<string>> declaredAll = components.Combine(lists)
            .Select(static (both, _) => both.Left.AddRange(both.Right));

        context.RegisterSourceOutput(project.Combine(packages).Combine(declaredAll.Combine(raised)).Combine(importers), static (spc, all) =>
        {
            ((((ProjectKind kind, string? ns, string? id, string needs), string referenced), (ImmutableArray<string> declared, ImmutableArray<string> raised)), ImmutableArray<string> importing) = all;
            ImmutableArray<string> registered = declared.AddRange(raised);
            if (kind == ProjectKind.Game)
            {
                string[] registrars = referenced.Length == 0 ? [] : referenced.Split(';');
                spc.AddSource("AbyssGame.g.cs", Emit(registered, registrars));
                if (!importing.IsEmpty)
                {
                    spc.AddSource("AbyssGame.Importers.g.cs", EmitImporters(importing, null, "AbyssGame", "internal static partial class"));
                }
            }
            else if (kind == ProjectKind.Package && id is not null)
            {
                spc.AddSource("AbyssPackage.g.cs", EmitPackage(registered, ns, id, needs.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)));
                if (!importing.IsEmpty)
                {
                    spc.AddSource("AbyssPackage.Importers.g.cs", EmitImporters(importing, ns, "AbyssPackage", "public static partial class"));
                }
            }
        });
    }

    /// <summary>
    /// A component's name as code outside it writes it - <c>global::Abyss.Orbit.Wobble</c> - or null
    /// for one the game's own code cannot reach from outside it, or one the component generator gives
    /// no <c>Register</c>.
    /// </summary>
    private static string? Reachable(ISymbol symbol)
    {
        if (symbol is not INamedTypeSymbol type || !type.IsUnmanagedType || type.IsGenericType)
        {
            return null;
        }

        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (at.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return null;
            }
        }

        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// An importer's name as code outside it writes it - <c>global::Acme.Fonts.BitmapFontImporter</c> - or
    /// null for a class that is no importer the editor can make: abstract, generic, without a public
    /// constructor taking nothing, not derived from <c>FileImporter</c>, or out of reach.
    /// </summary>
    private static string? Importer(ISymbol symbol)
    {
        if (symbol is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } type
            || !type.InstanceConstructors.Any(static made => made.Parameters.IsEmpty && made.DeclaredAccessibility == Accessibility.Public))
        {
            return null;
        }

        bool imports = false;
        for (INamedTypeSymbol? at = type.BaseType; at is not null && !imports; at = at.BaseType)
        {
            imports = at.OriginalDefinition.ToDisplayString() is var name && (name == FileImporterName || name.StartsWith(FileImporterName + "<", StringComparison.Ordinal));
        }

        if (!imports)
        {
            return null;
        }

        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (at.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return null;
            }
        }

        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// The editor-only plugin that registers an assembly's importers, nested in its <c>AbyssGame</c> or
    /// <c>AbyssPackage</c> and named by the assembly: a built game never builds it, and the editor
    /// builds it as it builds the game's other editor-only plugins.
    /// </summary>
    private static string EmitImporters(ImmutableArray<string> importers, string? ns, string holder, string declared)
    {
        string named = ns is null ? $"global::{holder}.AbyssImporters" : $"global::{ns}.{holder}.AbyssImporters";
        string indent = ns is null ? string.Empty : "    ";
        var writer = new StringBuilder();
        writer.Append("// <auto-generated/>\n#nullable enable\n\n");
        writer.Append("[assembly: global::Abyss.Core.AbyssPlugin<").Append(named).Append(">]\n\n");
        if (ns is not null)
        {
            writer.Append("namespace ").Append(ns).Append("\n{\n");
        }

        writer.Append(indent).Append(declared).Append(' ').Append(holder).Append('\n');
        writer.Append(indent).Append("{\n");
        writer.Append(indent).Append("    /// <summary>Has the editor import files with each importer declared here: written by the engine's source generator.</summary>\n");
        writer.Append(indent).Append("    [global::Abyss.Core.EditorOnly]\n");
        writer.Append(indent).Append("    internal sealed class AbyssImporters : global::Abyss.Core.IPlugin\n");
        writer.Append(indent).Append("    {\n");
        writer.Append(indent).Append("        /// <inheritdoc/>\n");
        writer.Append(indent).Append("        public void Build(global::Abyss.Core.Schedule schedule)\n");
        writer.Append(indent).Append("        {\n");
        foreach (string importer in importers.Distinct().OrderBy(static name => name, StringComparer.Ordinal))
        {
            writer.Append(indent).Append("            schedule.ImportFiles<").Append(importer).Append(">();\n");
        }

        writer.Append(indent).Append("        }\n");
        writer.Append(indent).Append("    }\n");
        writer.Append(indent).Append("}\n");
        if (ns is not null)
        {
            writer.Append("}\n");
        }

        return writer.ToString();
    }

    /// <summary>A settings class's name as code outside it writes it, or null for one its generator gives no <c>Register</c>, or code outside cannot reach.</summary>
    private static string? ReachableClass(INamedTypeSymbol type)
    {
        if (!SettingsGenerator.Makeable(type))
        {
            return null;
        }

        for (INamedTypeSymbol? at = type; at is not null; at = at.ContainingType)
        {
            if (at.DeclaredAccessibility is Accessibility.Private or Accessibility.Protected or Accessibility.ProtectedAndInternal)
            {
                return null;
            }
        }

        return type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
    }

    /// <summary>
    /// The registrars of the packages a compilation references - <c>global::Acme.Demo.AbyssPackage</c> -
    /// each after the packages it needs, as each package's assembly says it is one
    /// (<c>Abyss.Core.AbyssPackageAttribute</c>).
    /// </summary>
    private static List<string> PackagesOf(Compilation compilation)
    {
        // Every package the game references, by its id, with the ids of the packages it needs, as
        // its assembly says them: not what the assembly references, since a game is compiled against
        // its packages' reference assemblies, which reference only what their public surface names.
        var packages = new Dictionary<string, (string Registrar, IReadOnlyList<string> Needs)>(StringComparer.Ordinal);
        foreach (IAssemblySymbol referenced in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            if (PackageOf(referenced) is { } package)
            {
                packages[package.Id] = (package.Registrar, package.Needs);
            }
        }

        var ordered = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string id)
        {
            if (!packages.TryGetValue(id, out (string Registrar, IReadOnlyList<string> Needs) package) || !seen.Add(id))
            {
                return;
            }

            foreach (string needed in package.Needs)
            {
                Visit(needed);
            }

            ordered.Add(package.Registrar);
        }

        foreach (string id in packages.Keys.OrderBy(static id => id, StringComparer.Ordinal))
        {
            Visit(id);
        }

        return ordered;
    }

    /// <summary>
    /// What a package's assembly says of it - its id, its registrar as code writes it, and the ids of
    /// the packages it needs; null for an assembly that is no package's.
    /// </summary>
    private static (string Id, string Registrar, IReadOnlyList<string> Needs)? PackageOf(IAssemblySymbol assembly)
    {
        foreach (AttributeData attribute in assembly.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == PackageAttributeName
                && attribute.ConstructorArguments.Length == 3
                && attribute.ConstructorArguments[0].Value is string id
                && attribute.ConstructorArguments[1].Value is INamedTypeSymbol registrar)
            {
                string[] needs = [.. attribute.ConstructorArguments[2].Values.Select(static needed => needed.Value).OfType<string>()];
                return (id, registrar.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), needs);
            }
        }

        return null;
    }

    private static string Emit(ImmutableArray<string> components, IReadOnlyList<string> packages)
    {
        var writer = new StringBuilder();
        writer.Append("""
            // <auto-generated/>
            #nullable enable

            /// <summary>
            /// This game, as the engine's player starts it: written by the engine's source generator.
            /// </summary>
            internal static partial class AbyssGame
            {
                /// <summary>Plays the game from where it is, and returns what it exits with: what its <c>Main</c> calls.</summary>
                /// <param name="args">The command line: <c>--pack</c> and a pack's path, to play from that pack.</param>
                public static int Run(string[] args) =>
                    global::Abyss.Core.Player.Run(typeof(AbyssGame).Assembly, PackageAssemblies, Register, args);

                /// <summary>Its packages' assemblies, whose plugins it plays, each after the packages it needs.</summary>
                private static readonly global::System.Reflection.Assembly[] PackageAssemblies = new global::System.Reflection.Assembly[]
                {

            """);

        foreach (string package in packages)
        {
            writer.Append("        typeof(").Append(package).Append(").Assembly,\n");
        }

        writer.Append("""
                };

                /// <summary>Registers every component, animation event and project's settings the game and its packages declare, and their UI documents' classes: each package's, then the game's.</summary>
                public static void Register(global::Abyss.Core.World world)
                {

            """);

        foreach (string package in packages)
        {
            writer.Append("        ").Append(package).Append(".Register(world);\n");
        }

        foreach (string component in components.Distinct().OrderBy(static name => name, StringComparer.Ordinal))
        {
            writer.Append("        ").Append(component).Append(".Register(world);\n");
        }

        writer.Append("""
                    RegisterUi(world);
                }

                /// <summary>Has the engine make each UI document's class as its document is shown: written beside this, where the game has any.</summary>
                static partial void RegisterUi(global::Abyss.Core.World world);

                /// <summary>What a built game's executable starts it through, from Rust's <c>main</c>.</summary>
                [global::System.Runtime.InteropServices.UnmanagedCallersOnly(EntryPoint = "abyss_game_main")]
                private static int Start(int argc, nint argv) =>
                    global::Abyss.Core.Player.RunNative(typeof(AbyssGame).Assembly, PackageAssemblies, Register, argc, argv);
            }

            """);

        return writer.ToString();
    }

    /// <summary>
    /// A package's <c>AbyssPackage</c>, in its namespace: every component and event it declares
    /// registered in one call, which the game's registration calls, and its assembly marked as the
    /// package's, naming it, which is how a game's generator finds it.
    /// </summary>
    private static string EmitPackage(ImmutableArray<string> components, string? ns, string id, IReadOnlyList<string> needs)
    {
        string registrar = ns is null ? "global::AbyssPackage" : $"global::{ns}.AbyssPackage";
        string indent = ns is null ? string.Empty : "    ";
        var writer = new StringBuilder();
        writer.Append("// <auto-generated/>\n#nullable enable\n\n");
        writer.Append("[assembly: global::Abyss.Core.AbyssPackageAttribute(")
            .Append(SymbolDisplay.FormatLiteral(id, quote: true)).Append(", typeof(").Append(registrar).Append(')');
        foreach (string needed in needs)
        {
            writer.Append(", ").Append(SymbolDisplay.FormatLiteral(needed, quote: true));
        }

        writer.Append(")]\n\n");
        if (ns is not null)
        {
            writer.Append("namespace ").Append(ns).Append("\n{\n");
        }

        writer.Append(indent).Append("/// <summary>The package ").Append(id).Append(", as a game registers it: written by the engine's source generator.</summary>\n");
        writer.Append(indent).Append("public static partial class AbyssPackage\n");
        writer.Append(indent).Append("{\n");
        writer.Append(indent).Append("    /// <summary>Registers every component, animation event and project's settings the package declares, and its UI documents' classes: what the game's registration calls.</summary>\n");
        writer.Append(indent).Append("    /// <param name=\"world\">The world to register them in.</param>\n");
        writer.Append(indent).Append("    public static void Register(global::Abyss.Core.World world)\n");
        writer.Append(indent).Append("    {\n");
        foreach (string component in components.Distinct().OrderBy(static name => name, StringComparer.Ordinal))
        {
            writer.Append(indent).Append("        ").Append(component).Append(".Register(world);\n");
        }

        writer.Append(indent).Append("        RegisterUi(world);\n");
        writer.Append(indent).Append("    }\n\n");
        writer.Append(indent).Append("    /// <summary>Has the engine make each UI document's class as its document is shown: written beside this, where the package has any.</summary>\n");
        writer.Append(indent).Append("    static partial void RegisterUi(global::Abyss.Core.World world);\n");
        writer.Append(indent).Append("}\n");
        if (ns is not null)
        {
            writer.Append("}\n");
        }

        return writer.ToString();
    }
}
