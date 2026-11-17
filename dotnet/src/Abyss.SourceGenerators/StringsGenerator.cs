using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Abyss.Core;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace Abyss.SourceGenerators;

/// <summary>
/// Writes a key for each entry of each of a game's string tables, <c>Strings.Menu.Play</c>, as the
/// game is built and as its code is typed, so a string mistyped, or taken out of its table, is a
/// build error where it is used rather than a name shown as the game plays.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from the tables and their sidecars alone</b>, the table's identity in its sidecar and each
/// entry's in the table: a clone of the project builds the same keys with no editor running. A key
/// holds the two identities, so a renamed entry is the one string still, and its name, which shows
/// where no language has the string. Its summary is what the entry says in the game's default
/// language, read from its Localization settings, so a key says what it is as it is typed.
/// </para>
/// <para>How each is named is <see cref="StringCodeNames"/>'s, shared with the editor.</para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class StringsGenerator : IIncrementalGenerator
{
    private const string AssetsProperty = "build_property.AbyssAssets";

    private const string Extension = ".strings";

    /// <summary>A table read: its path under the assets, its identity, and its entries' names, identities and default texts.</summary>
    private sealed record Table(string Path, string Id, List<(string Key, uint Entry, string? Text)> Entries);

    /// <inheritdoc/>
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        IncrementalValueProvider<(ProjectKind Kind, string? Namespace, string? Assets)> project = context.AnalyzerConfigOptionsProvider.Select(static (options, _) =>
        {
            options.GlobalOptions.TryGetValue(AssetsProperty, out string? assets);
            return (Projects.KindOf(options.GlobalOptions), Projects.NamespaceOf(options.GlobalOptions), string.IsNullOrWhiteSpace(assets) ? null : assets!.Trim());
        });

        IncrementalValueProvider<ImmutableArray<(string Path, string? Text)>> files = context.AdditionalTextsProvider
            .Where(static file =>
                file.Path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                || file.Path.EndsWith(Extension + AddressSidecars.Extension, StringComparison.OrdinalIgnoreCase)
                || Normal(file.Path).EndsWith(LocalizationSettingsFile, StringComparison.OrdinalIgnoreCase))
            .Select(static (file, cancel) => (file.Path, file.GetText(cancel)?.ToString()))
            .Collect();

        context.RegisterSourceOutput(project.Combine(files), static (spc, both) =>
        {
            ((ProjectKind kind, string? ns, string? assets), ImmutableArray<(string Path, string? Text)> found) = both;
            if (kind == ProjectKind.Other || assets is null)
            {
                return;
            }

            string root = Normal(assets).TrimEnd('/') + "/";
            string? language = DefaultLanguage(found);
            var sidecars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string path, string? text) in found)
            {
                string normal = Normal(path);
                if (text is not null && normal.EndsWith(Extension + AddressSidecars.Extension, StringComparison.OrdinalIgnoreCase) && IdOf(text) is { } id)
                {
                    sidecars[normal.Substring(0, normal.Length - AddressSidecars.Extension.Length)] = id;
                }
            }

            var tables = new List<Table>();
            foreach ((string path, string? text) in found.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase))
            {
                string normal = Normal(path);
                if (text is null
                    || !normal.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
                    || !normal.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                    || !sidecars.TryGetValue(normal, out string? table))
                {
                    continue;
                }

                try
                {
                    tables.Add(new Table(normal.Substring(root.Length), table, Entries(text, language)));
                }
                catch (FormatException unread)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.StringTableUnread, Location.Create(path, default(TextSpan), default(LinePositionSpan)), normal.Substring(root.Length), unread.Message));
                }
            }

            spc.AddSource("Strings.g.cs", Emit(ns, tables, kind == ProjectKind.Package ? "public" : "internal"));
        });
    }

    /// <summary>The file the game's languages are in, as its path ends.</summary>
    private const string LocalizationSettingsFile = "settings/localization.json";

    /// <summary>The game's default language, as its Localization settings say; null where none do.</summary>
    private static string? DefaultLanguage(ImmutableArray<(string Path, string? Text)> found)
    {
        foreach ((string path, string? text) in found)
        {
            if (text is null || !Normal(path).EndsWith(LocalizationSettingsFile, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                return MiniJson.Read(text) is Dictionary<string, object?> settings && settings.TryGetValue("default", out object? first) && first is string { Length: > 0 } code ? code : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>The identity a sidecar gives its file, as 32 hexadecimal digits; null where it gives none.</summary>
    private static string? IdOf(string sidecar)
    {
        try
        {
            return MiniJson.Read(sidecar) is Dictionary<string, object?> read && read.TryGetValue("guid", out object? guid) && guid is string written && Guid.TryParse(written, out Guid parsed)
                ? parsed.ToString("N")
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>A table's entries in its order: each one's name, identity, and text in <paramref name="language"/>, or its first form there.</summary>
    /// <exception cref="FormatException">It is not a string table.</exception>
    private static List<(string Key, uint Entry, string? Text)> Entries(string text, string? language)
    {
        if (MiniJson.Read(text) is not Dictionary<string, object?> table || !table.ContainsKey("abyssStrings"))
        {
            throw new FormatException("it does not say which version of a string table it is (\"abyssStrings\")");
        }

        var entries = new List<(string Key, uint Entry, string? Text)>();
        if (!table.TryGetValue("entries", out object? listed) || listed is not Dictionary<string, object?> named)
        {
            return entries;
        }

        foreach (KeyValuePair<string, object?> entry in named)
        {
            if (!StringCodeNames.IsKey(entry.Key))
            {
                throw new FormatException($"\"{entry.Key}\" is no entry's name");
            }

            if (entry.Value is not Dictionary<string, object?> held || !held.TryGetValue("id", out object? id) || id is not double number || number < 1 || number > uint.MaxValue || number != Math.Floor(number))
            {
                throw new FormatException($"{entry.Key} has no identity (\"id\"), a whole number from 1");
            }

            string? said = null;
            if (language is not null && held.TryGetValue("text", out object? texts) && texts is Dictionary<string, object?> byLanguage && byLanguage.TryGetValue(language, out object? value))
            {
                said = value switch
                {
                    string plain => plain,
                    Dictionary<string, object?> forms => forms.Values.OfType<string>().FirstOrDefault(),
                    _ => null,
                };
            }

            entries.Add((entry.Key, (uint)number, said));
        }

        return entries;
    }

    private static string Emit(string? ns, List<Table> tables, string access)
    {
        Dictionary<string, string> names = StringCodeNames.Tables(tables.Select(table => table.Path));
        var writer = new IndentedWriter();
        writer.Line("// <auto-generated/>");
        writer.Line("#nullable enable");
        writer.Blank();
        if (ns is not null)
        {
            writer.Line($"namespace {ns};");
            writer.Blank();
        }

        string whose = access == "public" ? "package" : "game";
        writer.Line($"/// <summary>The {whose}'s strings, a class for each string table and a key for each entry, written from the tables as the {whose} is built: <c>world.Localization.Text({StringCodeNames.Root}.Menu.Play)</c>.</summary>");
        writer.Line($"{access} static class {StringCodeNames.Root}");
        writer.Open();
        bool first = true;
        foreach (Table table in tables.OrderBy(table => names[table.Path], StringComparer.Ordinal))
        {
            if (!first)
            {
                writer.Blank();
            }

            first = false;
            string name = names[table.Path];
            writer.Line($"/// <summary>The strings of {Escape(table.Path)}.</summary>");
            writer.Line($"{access} static class {name}");
            writer.Open();
            string identity = $"new global::Abyss.Core.AssetGuid(new global::System.Guid(\"{table.Id}\"))";
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach ((string key, uint entry, string? text) in table.Entries)
            {
                if (!seen.Add(key))
                {
                    continue;
                }

                writer.Line(text is null ? $"/// <summary>{Escape(key)}.</summary>" : $"/// <summary>{Escape(key)}: \"{Escape(OneLine(text))}\".</summary>");
                writer.Line($"{access} static readonly global::Abyss.Core.StringKey {StringCodeNames.Member(key, name)} = new({identity}, {entry.ToString(CultureInfo.InvariantCulture)}u, {Literal(name + "." + key)});");
            }

            writer.Close();
        }

        writer.Close();
        return writer.ToString();
    }

    /// <summary>A text's first line, cut short where it is long, for a summary.</summary>
    private static string OneLine(string text)
    {
        string line = text.Split('\n')[0].TrimEnd('\r');
        return line.Length > 80 ? line.Substring(0, 79) + "…" : line;
    }

    private static string Normal(string path) => path.Replace('\\', '/');

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private static string Literal(string text) => Microsoft.CodeAnalysis.CSharp.SymbolDisplay.FormatLiteral(text, quote: true);
}
