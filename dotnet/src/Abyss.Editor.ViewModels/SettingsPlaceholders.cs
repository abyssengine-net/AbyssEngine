using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The project's settings as a package's files name them, for a value each game sets:
/// <c>$(settings:ads.IOSAppId)</c> is the member <c>IOSAppId</c> of the settings kept in
/// <c>settings/ads.json</c>, a member of one it holds after another dot. Read from their files as a
/// built game reads them, each member the file does not set what it starts as.
/// </summary>
/// <remarks>
/// A member is one of settings that are a class: text, a number, or a yes or no, written as
/// <c>true</c> or <c>false</c>. Naming settings no code declares, a member they lack, a list or a
/// class, or one that is empty is a problem, which stops the build: a package that asks for a value
/// has nothing to work with without it.
/// </remarks>
public sealed class SettingsPlaceholders
{
    /// <summary>What starts a placeholder.</summary>
    public const string Opening = "$(settings:";

    private readonly string _home;
    private readonly Dictionary<string, SettingsType> _declared;
    private readonly Dictionary<string, JsonObject> _read = new(StringComparer.Ordinal);

    /// <param name="home">The game's folder, whose <c>settings</c> are read.</param>
    /// <param name="declared">The settings the game's and its packages' code declare.</param>
    public SettingsPlaceholders(string home, IReadOnlyList<SettingsType> declared)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(declared);
        _home = home;
        _declared = declared.GroupBy(type => type.File, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    }

    /// <summary>Settings of none: every placeholder is a problem.</summary>
    public static SettingsPlaceholders None { get; } = new(string.Empty, []);

    /// <summary>
    /// <paramref name="text"/> with each placeholder in it filled; one that cannot be is left as it is,
    /// and <paramref name="problems"/> told why.
    /// </summary>
    /// <param name="text">What a package's file says.</param>
    /// <param name="where">The file, for the problems: <c>acme.ads's ios/Info.plist</c>.</param>
    /// <param name="problems">Told of each placeholder that cannot be filled.</param>
    /// <param name="escape">What a value is made where the file does not read its text as it is; null where it does.</param>
    public string Fill(string text, string where, List<string> problems, Func<string, string>? escape = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(problems);
        int at = text.IndexOf(Opening, StringComparison.Ordinal);
        if (at < 0)
        {
            return text;
        }

        var filled = new StringBuilder();
        int from = 0;
        while (at >= 0)
        {
            int end = text.IndexOf(')', at);
            if (end < 0)
            {
                problems.Add($"{where} has {Opening} with no ) to end it: $(settings:ads.IOSAppId) names the member IOSAppId of the settings kept in settings/ads.json");
                break;
            }

            string placeholder = text[at..(end + 1)];
            filled.Append(text, from, at - from);
            string? value = ValueOf(text[(at + Opening.Length)..end], out string? why);
            filled.Append(value is null ? placeholder : escape is null ? value : escape(value));
            if (why is not null)
            {
                problems.Add($"{where} names {placeholder}, {why}");
            }

            from = end + 1;
            at = text.IndexOf(Opening, from, StringComparison.Ordinal);
        }

        filled.Append(text, from, text.Length - from);
        return filled.ToString();
    }

    /// <summary>The text of what <paramref name="named"/>, <c>ads.IOSAppId</c>, names; null with why where there is none.</summary>
    private string? ValueOf(string named, out string? why)
    {
        why = null;
        string[] parts = named.Split('.');
        if (parts.Length < 2 || parts.Any(part => part.Length == 0))
        {
            why = "which is not the settings' file and a member of them: $(settings:ads.IOSAppId) names the member IOSAppId of the settings kept in settings/ads.json";
            return null;
        }

        if (!_declared.TryGetValue(parts[0], out SettingsType? type))
        {
            why = $"and no settings of the game or its packages are kept in settings/{parts[0]}.json";
            return null;
        }

        if (type.Shape is null)
        {
            why = $"and {type.Title} are settings of fixed-size fields, which a package's file cannot name: it names a member of settings that are a class";
            return null;
        }

        if (!_read.TryGetValue(type.File, out JsonObject? values))
        {
            string file = type.FileIn(_home);
            string? json = _home.Length > 0 && File.Exists(file) ? File.ReadAllText(file) : null;

            // Settings whose file cannot be read are what they start as, as the built game has them.
            values = ProjectSettingsFile.ReadValues(type, json).Values;
            _read[type.File] = values;
        }

        string path = string.Join('.', parts.Skip(1));
        JsonNode? value = values;
        foreach (string member in parts.Skip(1))
        {
            if (value is not JsonObject members || !members.TryGetPropertyValue(member, out value))
            {
                why = $"and {type.Title} have no member {path}";
                return null;
            }
        }

        if (value is JsonArray or JsonObject)
        {
            why = $"and {path} of {type.Title} is a list or a class, not text, a number or a yes or no";
            return null;
        }

        // A number as JSON writes it, whatever the culture.
        string? text = value?.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.Number => value.ToJsonString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => null,
        };
        if (string.IsNullOrEmpty(text))
        {
            why = $"and {path} of {type.Title} is not set: give it in Project Settings > {type.Title}";
            return null;
        }

        return text;
    }
}
