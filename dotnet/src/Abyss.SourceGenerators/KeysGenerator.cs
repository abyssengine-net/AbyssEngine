using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators;

/// <summary>
/// Gives a game the keys its settings' lists make (<c>[Keys]</c>): a class of them for each list, a
/// key for each item named as its <c>[KeyName]</c> member says, read from the game's own file -
/// <c>Products.Gems100</c>. The lists are the game's own settings', found in its code, and its packages',
/// as each package's assembly says them.
/// </summary>
/// <remarks>
/// A list the game has no file of, or whose file cannot be read, gives an empty class, so code naming
/// it still builds until a key it names is gone. A name no key can have, or one two items share, is
/// passed over and said; Project Settings says it first, as it is typed.
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class KeysGenerator : IIncrementalGenerator
{
    private const string KeysName = "Abyss.Core.KeysAttribute";
    private const string KeyNameName = "Abyss.Core.KeyNameAttribute";
    private const string SettingsName = "Abyss.Core.ProjectSettingsAttribute";
    private const string PackageKeysName = "Abyss.Core.SettingsKeysAttribute";

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(bool Game, string? Namespace)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
            (Projects.KindOf(options.GlobalOptions) == ProjectKind.Game, Projects.NamespaceOf(options.GlobalOptions)));

        // The game's own: a member marked [Keys] of a class marked [ProjectSettings].
        IncrementalValueProvider<ImmutableArray<KeyedList>> own = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                KeysName,
                predicate: static (node, _) => node is PropertyDeclarationSyntax or VariableDeclaratorSyntax,
                transform: static (ctx, _) => Own(ctx))
            .Where(static list => list is not null)
            .Select(static (list, _) => list!)
            .Collect();

        // Its packages', as each package's assembly says them.
        IncrementalValueProvider<ImmutableArray<KeyedList>> packaged = context.CompilationProvider
            .Select(static (compilation, _) => Packaged(compilation));

        IncrementalValueProvider<ImmutableArray<(string Name, string Path, string? Text)>> files = context.AdditionalTextsProvider
            .Where(static file => IsSettingsFile(file.Path))
            .Select(static (file, cancel) => (Path.GetFileNameWithoutExtension(file.Path), file.Path, file.GetText(cancel)?.ToString()))
            .Collect();

        context.RegisterSourceOutput(project.Combine(own).Combine(packaged).Combine(files), static (spc, all) =>
        {
            ((((bool game, string? ns), ImmutableArray<KeyedList> ownLists), ImmutableArray<KeyedList> packageLists), ImmutableArray<(string Name, string Path, string? Text)> found) = all;
            if (!game)
            {
                return;
            }

            var made = new Dictionary<string, KeyedList>(StringComparer.Ordinal);
            foreach (KeyedList list in ownLists.OrderBy(list => list.Settings, StringComparer.Ordinal).Concat(packageLists))
            {
                if (made.TryGetValue(list.Name, out KeyedList? first))
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.SettingsKeysTwice, list.Location ?? Location.None, $"{first.Settings}'s {first.List}", $"{list.Settings}'s {list.List}", list.Name));
                    continue;
                }

                made[list.Name] = list;
                (string Name, string Path, string? Text) file = found.FirstOrDefault(each => string.Equals(each.Name, list.File, StringComparison.OrdinalIgnoreCase));
                spc.AddSource($"{list.Name}.keys.g.cs", Emit(ns, list, Names(list, file, spc)));
            }
        });
    }

    /// <summary>Whether <paramref name="path"/> is one of a game's settings files: <c>settings/*.json</c>.</summary>
    private static bool IsSettingsFile(string path)
    {
        string normal = path.Replace('\\', '/');
        return normal.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            && (normal.Contains("/settings/") || normal.StartsWith("settings/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A list of the game's own settings that makes keys, or null where its settings or its items cannot, which the settings generator says.</summary>
    private static KeyedList? Own(GeneratorAttributeSyntaxContext context)
    {
        if (context.TargetSymbol.ContainingType is not { TypeKind: TypeKind.Class } settings
            || settings.GetAttributes().FirstOrDefault(attribute => attribute.AttributeClass?.ToDisplayString() == SettingsName) is not { } marked
            || context.Attributes.FirstOrDefault() is not { ConstructorArguments.Length: 2 } keys
            || keys.ConstructorArguments[0].Value is not string name
            || keys.ConstructorArguments[1].Value is not INamedTypeSymbol key)
        {
            return null;
        }

        ITypeSymbol? held = context.TargetSymbol switch
        {
            IPropertySymbol property => property.Type,
            IFieldSymbol field => field.Type,
            _ => null,
        };
        ITypeSymbol? item = held switch
        {
            IArrayTypeSymbol array => array.ElementType,
            INamedTypeSymbol { IsGenericType: true } generic when generic.ConstructedFrom.ToDisplayString() == "System.Collections.Generic.List<T>" => generic.TypeArguments[0],
            _ => null,
        };
        string? namedBy = item?.GetMembers()
            .Where(member => member.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == KeyNameName))
            .Select(member => member.Name)
            .FirstOrDefault();
        if (namedBy is null)
        {
            return null;
        }

        string title = (marked.ConstructorArguments.FirstOrDefault().Value as string ?? string.Empty).Trim();
        string file = marked.NamedArguments.Where(pair => pair.Key == "File").Select(pair => pair.Value.Value as string).FirstOrDefault()
            ?? Abyss.Core.ProjectSettingsNames.FileOf(title);
        return new KeyedList(file, context.TargetSymbol.Name, namedBy, name, key.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), settings.ToDisplayString())
        {
            Location = context.TargetNode.GetLocation(),
        };
    }

    /// <summary>The lists of a compilation's packages that make keys, as their assemblies say.</summary>
    private static ImmutableArray<KeyedList> Packaged(Compilation compilation) => compilation.SourceModule.ReferencedAssemblySymbols
        .SelectMany(assembly => assembly.GetAttributes()
            .Where(attribute => attribute.AttributeClass?.ToDisplayString() == PackageKeysName && attribute.ConstructorArguments.Length == 5)
            .Select(attribute => (Assembly: assembly.Name, Arguments: attribute.ConstructorArguments)))
        .Where(said => said.Arguments.Take(4).All(argument => argument.Value is string) && said.Arguments[4].Value is INamedTypeSymbol)
        .Select(said => new KeyedList(
            (string)said.Arguments[0].Value!,
            (string)said.Arguments[1].Value!,
            (string)said.Arguments[2].Value!,
            (string)said.Arguments[3].Value!,
            ((INamedTypeSymbol)said.Arguments[4].Value!).ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            said.Assembly))
        .OrderBy(list => list.Settings, StringComparer.Ordinal)
        .ThenBy(list => list.List, StringComparer.Ordinal)
        .ToImmutableArray();

    /// <summary>
    /// The keys' names the list's items have in the game's file, in its order; empty where it has no file
    /// or it cannot be read. A name no key can have, and one an item before it had, are passed over and said.
    /// </summary>
    private static List<string> Names(KeyedList list, (string Name, string Path, string? Text) file, SourceProductionContext spc)
    {
        var names = new List<string>();
        if (file.Text is null)
        {
            return names;
        }

        Location where = Location.Create(file.Path, default(TextSpan), default(LinePositionSpan));
        object? read;
        try
        {
            read = MiniJson.Read(file.Text);
        }
        catch (FormatException refused)
        {
            spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.SettingsKeysUnread, where, $"settings/{list.File}.json", $"it is not JSON, so {list.Name} has no keys: {refused.Message}"));
            return names;
        }

        if (read is not Dictionary<string, object?> root
            || !root.TryGetValue("fields", out object? fields) || fields is not Dictionary<string, object?> members
            || !members.TryGetValue(list.List, out object? held) || held is not List<object?> items)
        {
            return names;
        }

        for (int index = 0; index < items.Count; index++)
        {
            string? name = items[index] is Dictionary<string, object?> item && item.TryGetValue(list.NamedBy, out object? named) ? named as string : null;
            string at = $"{list.List}[{index}]";
            if (name is null || !SyntaxFacts.IsValidIdentifier(name) || SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None)
            {
                spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.SettingsKeysUnread, where, $"settings/{list.File}.json", $"{at} is named \"{name}\", which no key can be, so {list.Name} has no key for it"));
            }
            else if (names.Contains(name))
            {
                spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.SettingsKeysUnread, where, $"settings/{list.File}.json", $"{at} is named {name}, as an item before it is, so {list.Name}.{name} is that one's"));
            }
            else
            {
                names.Add(name);
            }
        }

        return names;
    }

    private static string Emit(string? ns, KeyedList list, List<string> names)
    {
        var writer = new StringBuilder();
        writer.Append("// <auto-generated/>\n#nullable enable\n\n");
        string indent = string.Empty;
        if (ns is not null)
        {
            writer.Append("namespace ").Append(ns).Append("\n{\n");
            indent = "    ";
        }

        writer.Append(indent).Append("/// <summary>The keys of ").Append(list.Settings).Append("'s ").Append(list.List)
            .Append(", one for each item, named as its ").Append(list.NamedBy).Append(" says: written by the engine's source generator.</summary>\n");
        writer.Append(indent).Append("internal static class ").Append(list.Name).Append('\n').Append(indent).Append("{\n");
        foreach (string name in names)
        {
            writer.Append(indent).Append("    internal static readonly ").Append(list.Key).Append(' ').Append(name)
                .Append(" = new(").Append(SymbolDisplay.FormatLiteral(name, quote: true)).Append(");\n\n");
        }

        writer.Append(indent).Append("    /// <summary>Every key, in the order the list has them.</summary>\n");
        writer.Append(indent).Append("    internal static global::System.Collections.Generic.IReadOnlyList<").Append(list.Key).Append("> All { get; } = new ")
            .Append(list.Key).Append("[] { ").Append(string.Join(", ", names)).Append(" };\n");
        writer.Append(indent).Append("}\n");
        if (ns is not null)
        {
            writer.Append("}\n");
        }

        return writer.ToString();
    }

    /// <summary>A list that makes keys: its settings' file, the list, the member that names each key, the class of keys, what each is, and whose settings they are.</summary>
    private sealed record KeyedList(string File, string List, string NamedBy, string Name, string Key, string Settings)
    {
        /// <summary>Where the game's own is marked; null for a package's.</summary>
        public Location? Location { get; init; }
    }
}
