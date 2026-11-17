using System.Text;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>Which digits a game writes its numbers in.</summary>
public enum NumberDigits
{
    /// <summary>Each language's as Unicode CLDR says it writes them: Bengali, Persian, Marathi, Burmese and Nepali their own, every other Latin ones.</summary>
    Language,

    /// <summary>Latin digits, 0 to 9, in every language.</summary>
    Latin,

    /// <summary>Each language's own where it has some: Arabic ١٢٣, Hindi १२३, Thai ๑๒๓.</summary>
    Native,
}

/// <summary>What a string none of the languages it is looked for in has shows, and where it is looked for.</summary>
public enum MissingStrings
{
    /// <summary>A string missing from the language in use is looked for in those it falls back to: its code shortened, then the default.</summary>
    FallBack,

    /// <summary>A string missing from the language in use shows its name, <c>Menu.Play</c>, which shows a translation's gaps as the game plays.</summary>
    ShowName,
}

/// <summary>
/// A game's languages: <c>settings/localization.json</c> beside the game's assets, which Project
/// Settings' Localization page lays out — whether the game is localized, its languages, the one it
/// is written in, which it starts in, and what a missing string shows.
/// </summary>
/// <remarks>
/// A project without the file is not localized, and nothing of localization runs. Ticking
/// <b>Localize this game</b> writes it; unticking keeps the languages for later, the game unlocalized.
/// </remarks>
public sealed class LocalizationSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "localization.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/localization.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonWriterOptions Options = new() { Indented = true, NewLine = "\n" };

    /// <summary>Whether the game is localized; false keeps the languages, unused.</summary>
    public bool Enabled { get; set; }

    /// <summary>The game's languages, by their codes as BCP 47 writes them, in the order a menu lists them.</summary>
    public List<string> Languages { get; set; } = [];

    /// <summary>The language the game is written in, one of <see cref="Languages"/>: what every other falls back to, and the game starts in where nothing else says.</summary>
    public string Default { get; set; } = string.Empty;

    /// <summary>Whether a game starts in the language the player last chose, where they chose one.</summary>
    public bool SavedChoiceFirst { get; set; } = true;

    /// <summary>Whether a game starts in the system's language where the game has it, or one of the same language, before its default.</summary>
    public bool SystemLanguage { get; set; } = true;

    /// <summary>What a string missing from the language in use shows.</summary>
    public MissingStrings Missing { get; set; } = MissingStrings.FallBack;

    /// <summary>Whether the Localization window shows each entry's note for translators, and a spreadsheet exported has them; off unless a project turns it on.</summary>
    public bool Notes { get; set; }

    /// <summary>Which digits numbers are written in: each language's, Latin ones, or each language's own.</summary>
    public NumberDigits Digits { get; set; }

    /// <summary>Whether the game is localized and has a language to be shown in: what a game uses.</summary>
    public bool Localized => Enabled && Languages.Count > 0;

    /// <summary>Where a game keeps it: <c>settings/localization.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's settings; those of a game not localized where it has no file.</summary>
    /// <exception cref="FormatException">The file is not settings this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static LocalizationSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new LocalizationSettings();
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, or its languages are none a game can have, saying why.</exception>
    public static LocalizationSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssLocalization", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of localization settings it is (\"abyssLocalization\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var settings = new LocalizationSettings();
            if (root.TryGetProperty("enabled", out JsonElement enabled))
            {
                settings.Enabled = enabled.GetBoolean();
            }

            if (root.TryGetProperty("languages", out JsonElement languages))
            {
                settings.Languages = languages.EnumerateArray().Select(code => code.GetString() ?? string.Empty).ToList();
            }

            if (root.TryGetProperty("default", out JsonElement first))
            {
                settings.Default = first.GetString() ?? string.Empty;
            }

            if (root.TryGetProperty("savedChoiceFirst", out JsonElement saved))
            {
                settings.SavedChoiceFirst = saved.GetBoolean();
            }

            if (root.TryGetProperty("systemLanguage", out JsonElement system))
            {
                settings.SystemLanguage = system.GetBoolean();
            }

            if (root.TryGetProperty("notes", out JsonElement notes))
            {
                settings.Notes = notes.ValueKind == JsonValueKind.True;
            }

            if (root.TryGetProperty("digits", out JsonElement digits))
            {
                settings.Digits = digits.GetString() switch
                {
                    "language" => NumberDigits.Language,
                    "latin" => NumberDigits.Latin,
                    "native" => NumberDigits.Native,
                    var other => throw new FormatException($"its numbers are written in \"{other}\" digits, which are none of \"language\", \"latin\" and \"native\""),
                };
            }

            if (root.TryGetProperty("missing", out JsonElement missing))
            {
                settings.Missing = missing.GetString() switch
                {
                    "fallBack" => MissingStrings.FallBack,
                    "showName" => MissingStrings.ShowName,
                    var other => throw new FormatException($"a missing string shows \"{other}\", which is neither \"fallBack\" nor \"showName\""),
                };
            }

            return settings.WhyNot() is { } why ? throw new FormatException(why) : settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or FormatException)
        {
            throw new FormatException($"it is not localization settings: {refused.Message}", refused);
        }
    }

    /// <summary>
    /// What is wrong with the languages: a code that is none, or not as BCP 47 writes it, a language
    /// twice, or a default that is not one of them while there are any; null when nothing is.
    /// </summary>
    public string? WhyNot()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string code in Languages)
        {
            string? written = Language.Canonical(code);
            if (written is null)
            {
                return $"\"{code}\" is no language's code";
            }

            if (!string.Equals(written, code, StringComparison.Ordinal))
            {
                return $"\"{code}\" is written \"{written}\"";
            }

            if (!seen.Add(code))
            {
                return $"{code} is among its languages twice";
            }
        }

        if (Languages.Count > 0 && !seen.Contains(Default))
        {
            return Default.Length == 0 ? "it has languages and no default" : $"its default, {Default}, is not among its languages";
        }

        return null;
    }

    /// <summary>The settings as their file holds them.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssLocalization", CurrentVersion);
            writer.WriteBoolean("enabled", Enabled);
            writer.WriteStartArray("languages");
            foreach (string code in Languages)
            {
                writer.WriteStringValue(code);
            }

            writer.WriteEndArray();
            writer.WriteString("default", Default);
            writer.WriteBoolean("savedChoiceFirst", SavedChoiceFirst);
            writer.WriteBoolean("systemLanguage", SystemLanguage);
            writer.WriteString("missing", Missing == MissingStrings.ShowName ? "showName" : "fallBack");
            if (Notes)
            {
                writer.WriteBoolean("notes", true);
            }

            if (Digits != NumberDigits.Language)
            {
                writer.WriteString("digits", Digits == NumberDigits.Latin ? "latin" : "native");
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }

    /// <summary>Writes the settings into a game's folder.</summary>
    public void Write(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, ToJson());
    }

    /// <summary>A copy, to change without changing this.</summary>
    public LocalizationSettings Copy()
    {
        var copy = (LocalizationSettings)MemberwiseClone();
        copy.Languages = [.. Languages];
        return copy;
    }
}
