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
/// Writes a key for each entry of each of a game's string tables (<c>Strings.Menu.Play</c>), and for an
/// entry whose text has arguments a method taking each by name (<c>Strings.Hud.Coins(count)</c>), during
/// builds and while code is typed, so a mistyped or removed string, or a wrong, missing or extra
/// argument, is a build error where it is used, not a raw name shown during play.
/// </summary>
/// <remarks>
/// <para>
/// It reads only the tables and their sidecars (the table's identity in its sidecar, each entry's in
/// the table), so a fresh clone builds the same keys with no editor. A key holds both identities, so a
/// renamed entry is still the same string, and its name, shown where no language has the string. Its
/// summary is the entry's text in the game's default language, from its Localization settings, so a
/// key explains itself as it is typed.
/// </para>
/// <para>
/// An entry's arguments are those its text in the default language names, which a translation keeps
/// to: one a translation names that the default's text does not is a warning, as code has no
/// parameter for it. Where the default language has no text of an entry, every language's arguments
/// are its.
/// </para>
/// <para>Naming is <see cref="StringCodeNames"/>'s, shared with the editor.</para>
/// </remarks>
[Generator(LanguageNames.CSharp)]
public sealed class StringsGenerator : IIncrementalGenerator
{
    private const string AssetsProperty = "build_property.AbyssAssets";

    private const string Extension = ".strings";

    /// <summary>A table read: its path under the assets, its identity, and its entries.</summary>
    private sealed record Table(string Path, string Id, List<Entry> Entries);

    /// <summary>
    /// An entry read: its name, its identity, its text in the default language, the arguments code fills
    /// it in with, and each argument another language names that the default's text does not.
    /// </summary>
    private sealed record Entry(string Key, uint Id, string? Text, List<string> Arguments, List<(string Language, string Argument)> Strays);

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

                string under = normal.Substring(root.Length);
                Location where = Location.Create(path, default(TextSpan), default(LinePositionSpan));
                try
                {
                    var read = new Table(under, table, Entries(text, language));
                    tables.Add(read);
                    foreach (Entry entry in read.Entries)
                    {
                        foreach ((string other, string argument) in entry.Strays)
                        {
                            spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.StringArgumentStray, where, entry.Key, under, argument, other, language));
                        }

                        if (entry.Arguments.Count > StringCodeNames.MostArguments)
                        {
                            spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.StringArgumentsTooMany, where, entry.Key, under, entry.Arguments.Count, StringCodeNames.MostArguments));
                        }
                    }
                }
                catch (FormatException unread)
                {
                    spc.ReportDiagnostic(Diagnostic.Create(Diagnostics.StringTableUnread, where, under, unread.Message));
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

    /// <summary>
    /// A table's entries in its order: each one's name, identity, text in <paramref name="language"/> or
    /// its first form there, and arguments.
    /// </summary>
    /// <exception cref="FormatException">It is not a string table.</exception>
    private static List<Entry> Entries(string text, string? language)
    {
        if (MiniJson.Read(text) is not Dictionary<string, object?> table || !table.ContainsKey("abyssStrings"))
        {
            throw new FormatException("it does not say which version of a string table it is (\"abyssStrings\")");
        }

        var entries = new List<Entry>();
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

            string? plural = null;
            if (held.TryGetValue("plural", out object? by))
            {
                plural = by is string { Length: > 0 } picked ? picked : StringCodeNames.Count;
            }

            var texts = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
            string? said = null;
            if (held.TryGetValue("text", out object? given) && given is Dictionary<string, object?> byLanguage)
            {
                foreach (KeyValuePair<string, object?> written in byLanguage)
                {
                    if (written.Value is string plain)
                    {
                        texts[written.Key] = [plain];
                    }
                    else if (written.Value is Dictionary<string, object?> forms)
                    {
                        plural ??= StringCodeNames.Count;
                        texts[written.Key] = [.. StringCodeNames.Forms.Select(form => forms.TryGetValue(form, out object? value) ? value as string : null).OfType<string>()];
                    }

                    if (written.Key == language)
                    {
                        said = written.Value switch
                        {
                            string alone => alone,
                            Dictionary<string, object?> each => each.Values.OfType<string>().FirstOrDefault(),
                            _ => null,
                        };
                    }
                }
            }

            List<string> arguments;
            var strays = new List<(string Language, string Argument)>();
            if (language is not null && texts.TryGetValue(language, out List<string>? own) && own.Count > 0)
            {
                arguments = StringCodeNames.Arguments(own, plural);
                foreach (KeyValuePair<string, List<string>> other in texts)
                {
                    if (other.Key != language)
                    {
                        strays.AddRange(StringCodeNames.Arguments(other.Value, null).Where(argument => !arguments.Contains(argument)).Select(argument => (other.Key, argument)));
                    }
                }
            }
            else
            {
                arguments = StringCodeNames.Arguments(texts.Values.SelectMany(each => each), plural);
            }

            entries.Add(new Entry(entry.Key, (uint)number, said, arguments, strays));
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
        writer.Line($"/// <summary>The {whose}'s strings, a class for each string table and a key for each entry, written from the tables as the {whose} is built: <c>world.Localization.Text({StringCodeNames.Root}.Menu.Play)</c>; an entry with arguments a method taking them, <c>{StringCodeNames.Root}.Hud.Coins(coins)</c>.</summary>");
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
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (Entry entry in table.Entries)
            {
                if (!seen.Add(entry.Key))
                {
                    continue;
                }

                string member = StringCodeNames.Member(entry.Key, name);
                string id = entry.Id.ToString(CultureInfo.InvariantCulture) + "u";
                string named = Literal(name + "." + entry.Key);
                writer.Line(entry.Text is null ? $"/// <summary>{Escape(entry.Key)}.</summary>" : $"/// <summary>{Escape(entry.Key)}: \"{Escape(OneLine(entry.Text))}\".</summary>");
                if (StringCodeNames.Typed(entry.Arguments.Count))
                {
                    // Its key is made at each call, as a field of its own could take an entry's name; a Guid of
                    // its parts is made with no parsing. The arguments are a collection expression, which C# 12
                    // puts on the stack, not params, which takes a span only from C# 13.
                    string[] parameters = StringCodeNames.Parameters(entry.Arguments);
                    string taking = string.Join(", ", parameters.Select(parameter => "global::Abyss.Core.LocalizedValue " + parameter));
                    string giving = string.Join(", ", entry.Arguments.Select((argument, at) => $"new global::Abyss.Core.LocalizedArgument({Literal(argument)}, {parameters[at]})"));
                    writer.Line($"{access} static global::Abyss.Core.LocalizedText {member}({taking}) => new(new global::Abyss.Core.StringKey({GuidOf(table.Id)}, {id}, {named}), [{giving}]);");
                }
                else
                {
                    writer.Line($"{access} static readonly global::Abyss.Core.StringKey {member} = new(new global::Abyss.Core.AssetGuid(new global::System.Guid(\"{table.Id}\")), {id}, {named});");
                }
            }

            writer.Close();
        }

        writer.Close();
        return writer.ToString();
    }

    /// <summary>
    /// An asset identity of 32 hexadecimal digits as code that makes it from its parts, in the order a
    /// Guid writes them: <c>0f8a3c2e-7b1d-4e5f-9a6b-8c7d6e5f4a3b</c> is a, b, c, then eight bytes.
    /// </summary>
    private static string GuidOf(string hex)
    {
        IEnumerable<string> bytes = Enumerable.Range(0, 8).Select(at => "0x" + hex.Substring(16 + (2 * at), 2));
        return $"new global::Abyss.Core.AssetGuid(new global::System.Guid(0x{hex.Substring(0, 8)}u, 0x{hex.Substring(8, 4)}, 0x{hex.Substring(12, 4)}, {string.Join(", ", bytes)}))";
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
