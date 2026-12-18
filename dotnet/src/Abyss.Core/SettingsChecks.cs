using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Abyss.Core;

/// <summary>
/// What the attributes of settings that are a class ask of their values, checked: <see cref="RequiredAttribute"/>,
/// <see cref="UniqueAttribute"/>, <see cref="PatternAttribute"/> and <see cref="RangeAttribute"/>, each
/// problem said where it is. Read from their description alone, so the editor and a pack check them
/// without the class.
/// </summary>
public static class SettingsChecks
{
    /// <summary>How long a pattern may take on one text before it is given up as a problem of its own.</summary>
    private static readonly TimeSpan PatternTime = TimeSpan.FromMilliseconds(100);

    private static readonly ConcurrentDictionary<string, Regex?> Patterns = new(StringComparer.Ordinal);

    /// <summary>The problems with <paramref name="values"/>, every member's, in the order the class declares them.</summary>
    /// <param name="shape">The class, described.</param>
    /// <param name="values">Its values, as <see cref="ProjectSettingsFile.ReadValues"/> gives them.</param>
    /// <param name="keys">
    /// The names of the keys of a class of keys, which a key must be one of: those of the list that
    /// makes them, or null where none does. None at all leaves a key that is named unchecked.
    /// </param>
    public static IReadOnlyList<SettingsProblem> Check(SettingsShape shape, JsonObject values, Func<string, IReadOnlyCollection<string>?>? keys = null)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(values);
        var problems = new List<SettingsProblem>();
        Object(shape, values, string.Empty, problems, keys);
        return problems;
    }

    /// <summary>
    /// The names of the keys <paramref name="list"/>, a list marked <see cref="KeysAttribute"/>, makes
    /// of its settings' <paramref name="values"/>: each item's member marked <see cref="KeyNameAttribute"/>,
    /// in the list's order, blank ones left out.
    /// </summary>
    public static IReadOnlyList<string> KeyNames(SettingsMember list, JsonObject? values)
    {
        ArgumentNullException.ThrowIfNull(list);
        string? named = list.Object?.Members.FirstOrDefault(member => member.KeyName)?.Name;
        if (named is null || values?[list.Name] is not JsonArray items)
        {
            return [];
        }

        return [.. items
            .Select(item => (item as JsonObject)?[named] is JsonValue held && held.TryGetValue(out string? text) ? text : null)
            .OfType<string>()
            .Where(text => !string.IsNullOrWhiteSpace(text))];
    }

    /// <summary>
    /// Whether a member of <paramref name="shape"/>, or of a class it holds, names a key: settings a
    /// change to another's list can make wrong, so checked again as any settings change.
    /// </summary>
    public static bool NamesKeys(SettingsShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Members.Any(member => member.Kind == SettingsValueKind.Key || (member.Object is { } held && NamesKeys(held)));
    }

    private static void Object(SettingsShape shape, JsonObject values, string at, List<SettingsProblem> problems, Func<string, IReadOnlyCollection<string>?>? keys)
    {
        foreach (SettingsMember member in shape.Members)
        {
            string path = at.Length == 0 ? member.Name : at + "/" + member.Name;
            JsonNode? node = values[member.Name];
            if (member.IsList)
            {
                List(member, node as JsonArray, path, problems, keys);
            }
            else
            {
                if (member.KeyName)
                {
                    KeyName(node, path, problems);
                }
                else if (member.Required && Blank(member, node))
                {
                    problems.Add(new SettingsProblem(path, "Required."));
                }

                Value(member, node, path, problems, keys);
            }
        }
    }

    private static void List(SettingsMember member, JsonArray? items, string path, List<SettingsProblem> problems, Func<string, IReadOnlyCollection<string>?>? keys)
    {
        if (member.Required && (items is null || items.Count == 0))
        {
            problems.Add(new SettingsProblem(path, "Required: add one."));
        }

        if (items is null)
        {
            return;
        }

        for (int index = 0; index < items.Count; index++)
        {
            Value(member, items[index], Item(path, index), problems, keys);
        }

        // A list of values whose items may not repeat.
        if (member.Unique && member.Kind != SettingsValueKind.Object)
        {
            Repeated(
                Enumerable.Range(0, items.Count).Select(index => (KeyOf(items[index]), Item(path, index), Shown(items[index]))),
                problems);
        }

        // A class's member that no two of the list's items may share.
        if (member.Object is not { } shape)
        {
            return;
        }

        foreach (SettingsMember held in shape.Members.Where(held => (held.Unique || held.KeyName) && !held.IsList))
        {
            Repeated(
                Enumerable.Range(0, items.Count).Select(index =>
                {
                    JsonNode? value = (items[index] as JsonObject)?[held.Name];
                    return (KeyOf(value), Item(path, index) + "/" + held.Name, Shown(value));
                }),
                problems);
        }
    }

    /// <summary>What a value of its own asks: its text's pattern, its number's range, a key that names one, and a class's members.</summary>
    private static void Value(SettingsMember member, JsonNode? node, string path, List<SettingsProblem> problems, Func<string, IReadOnlyCollection<string>?>? keys)
    {
        switch (member.Kind)
        {
            case SettingsValueKind.Text when member.Pattern is { } pattern
                && node is JsonValue held && held.TryGetValue(out string? text) && !string.IsNullOrEmpty(text):
                if (Matches(pattern, text) is { } why)
                {
                    problems.Add(new SettingsProblem(path, why));
                }

                break;

            case SettingsValueKind.Object when node is JsonObject members && member.Object is { } shape:
                Object(shape, members, path, problems, keys);
                break;

            case SettingsValueKind.Key when member.KeyOf is { } of:
                string name = node is JsonValue named && named.TryGetValue(out string? picked) ? picked ?? string.Empty : string.Empty;
                IReadOnlyCollection<string>? known = keys?.Invoke(of);
                if (string.IsNullOrWhiteSpace(name))
                {
                    // A key its type lets be left out, a key struct's T?, is none.
                    if (!member.Nullable)
                    {
                        problems.Add(new SettingsProblem(path, $"Required: pick one of {of}."));
                    }
                }
                else if (keys is not null && known is null)
                {
                    problems.Add(new SettingsProblem(path, $"No list makes the keys {of}."));
                }
                else if (known is not null && !known.Contains(name))
                {
                    problems.Add(new SettingsProblem(path, $"{of} has no {name}."));
                }

                break;

            case not (SettingsValueKind.Bool or SettingsValueKind.Text or SettingsValueKind.Enum or SettingsValueKind.Object or SettingsValueKind.Key
                or SettingsValueKind.Vector2 or SettingsValueKind.Vector3 or SettingsValueKind.Vector4 or SettingsValueKind.Quaternion)
                when (member.Minimum is not null || member.Maximum is not null) && Number(node) is { } number
                && (number < (member.Minimum ?? double.MinValue) || number > (member.Maximum ?? double.MaxValue)):
                problems.Add(new SettingsProblem(path, $"Must be from {Said(member.Minimum)} to {Said(member.Maximum)}."));
                break;
        }
    }

    /// <summary>Each value two or more items share, said at each of them; blank text and none passed over.</summary>
    private static void Repeated(IEnumerable<(string? Key, string Path, string Shown)> values, List<SettingsProblem> problems)
    {
        foreach (IGrouping<string, (string? Key, string Path, string Shown)> same in values
            .Where(value => value.Key is not null)
            .GroupBy(value => value.Key!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1))
        {
            problems.AddRange(same.Select(value => new SettingsProblem(value.Path, $"Another item has {value.Shown} too.")));
        }
    }

    /// <summary>What a key's name asks: some, and a name C# can give a key, one it keeps for itself not among them.</summary>
    private static void KeyName(JsonNode? node, string path, List<SettingsProblem> problems)
    {
        string name = node is JsonValue held && held.TryGetValue(out string? text) ? text ?? string.Empty : string.Empty;
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add(new SettingsProblem(path, "Required: it names the key."));
        }
        else if (!(char.IsAsciiLetter(name[0]) || name[0] == '_') || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
        {
            problems.Add(new SettingsProblem(path, "A key's name is letters, digits and _, not starting with a digit."));
        }
        else if (Keywords.Contains(name))
        {
            problems.Add(new SettingsProblem(path, $"{name} is a word C# keeps for itself."));
        }
    }

    /// <summary>The words C# keeps for itself, which no key can be called.</summary>
    internal static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while",
    };

    private static bool Blank(SettingsMember member, JsonNode? node) => member.Kind switch
    {
        SettingsValueKind.Text => node is not JsonValue held || !held.TryGetValue(out string? text) || string.IsNullOrWhiteSpace(text),
        SettingsValueKind.Object => node is not JsonObject,
        _ => false,
    };

    /// <summary>Why <paramref name="text"/> does not match <paramref name="pattern"/>; null where it does.</summary>
    private static string? Matches(string pattern, string text)
    {
        Regex? regex = Patterns.GetOrAdd(pattern, static made =>
        {
            try
            {
                return new Regex(made, RegexOptions.CultureInvariant, PatternTime);
            }
            catch (ArgumentException)
            {
                return null;
            }
        });

        if (regex is null)
        {
            return $"{pattern} is no regular expression, so nothing matches it.";
        }

        try
        {
            return regex.IsMatch(text) ? null : $"Must match {pattern}.";
        }
        catch (RegexMatchTimeoutException)
        {
            return $"{pattern} took too long to match.";
        }
    }

    /// <summary>What two values are compared by: text as written, a number as JSON writes it; null for blank text and none.</summary>
    private static string? KeyOf(JsonNode? node) => node switch
    {
        JsonValue held when held.TryGetValue(out string? text) => string.IsNullOrWhiteSpace(text) ? null : "t:" + text,
        null => null,
        _ => "j:" + node.ToJsonString(),
    };

    private static string Shown(JsonNode? node) => node is JsonValue held && held.TryGetValue(out string? text)
        ? "\"" + text + "\""
        : node?.ToJsonString() ?? "none";

    private static double? Number(JsonNode? node) => node is not JsonValue value ? null
        : value.TryGetValue(out double number) ? number
        : value.TryGetValue(out long whole) ? whole
        : value.TryGetValue(out ulong large) ? large
        : null;

    private static string Said(double? bound) => bound is { } value ? value.ToString(CultureInfo.InvariantCulture) : "any";

    private static string Item(string path, int index) => path + "/" + index.ToString(CultureInfo.InvariantCulture);
}
