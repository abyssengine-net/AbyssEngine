using System.Globalization;
using System.Text;
using System.Text.Json;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A game's interface as a whole: <c>settings/ui.json</c> beside the game's assets, which Project
/// Settings' UI page lays out — the theme every document is styled by, and the screen its documents
/// are laid out for.
/// </summary>
/// <remarks>
/// <para>
/// <b>The theme</b> is a stylesheet (<see cref="StyleSheetFiles"/>) beneath each document's own:
/// colors and fonts said once for the whole game, which a document's sheets say otherwise where
/// they say as much. Named by its path and its identity, so it is found where it has moved.
/// </para>
/// <para>
/// <b>The reference resolution</b> is the screen a document is laid out for, scaled from there to
/// the one it is drawn on: matching its width at <see cref="MatchHeight"/> zero, its height at
/// one. A game's code can say otherwise as it plays (<see cref="World.SetUiReference"/>).
/// </para>
/// <para>
/// A game with no <c>ui.json</c> has no theme and is laid out for 1920 by 1080, matching the height.
/// </para>
/// </remarks>
public sealed class UiSettings
{
    /// <summary>The file, under the game's settings folder.</summary>
    public const string FileName = "ui.json";

    /// <summary>What it is called in a game's folder and in its pack: <c>settings/ui.json</c>.</summary>
    public const string PathName = BuildSettings.FolderName + "/" + FileName;

    /// <summary>The version of the file this build writes, and the newest it reads.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>The theme's path under the asset root; null for none.</summary>
    public string? Theme { get; set; }

    /// <summary>The theme's identity, which finds it where it has moved; <see cref="AssetGuid.None"/> where it is not known.</summary>
    public AssetGuid ThemeId { get; set; }

    /// <summary>How wide a screen the interface is laid out for, in pixels.</summary>
    public float ReferenceWidth { get; set; } = 1920f;

    /// <summary>How high a screen the interface is laid out for, in pixels.</summary>
    public float ReferenceHeight { get; set; } = 1080f;

    /// <summary>How far towards matching the height it is scaled: zero matches the width, one the height.</summary>
    public float MatchHeight { get; set; } = 1f;

    /// <summary>Whether it is scaled with the screen at all; off, it is drawn at the window's own scale.</summary>
    public bool Scaled { get; set; } = true;

    /// <summary>Where a game keeps it: <c>settings/ui.json</c> in its folder.</summary>
    public static string FileIn(string game) => Path.Combine(game, BuildSettings.FolderName, FileName);

    /// <summary>A game's settings; the defaults for one with no <c>ui.json</c>.</summary>
    /// <exception cref="FormatException">The file is not settings this build reads, saying why.</exception>
    /// <exception cref="IOException">The file is there and cannot be read.</exception>
    public static UiSettings Read(string game)
    {
        ArgumentException.ThrowIfNullOrEmpty(game);

        string file = FileIn(game);
        return File.Exists(file) ? Parse(File.ReadAllText(file)) : new UiSettings();
    }

    /// <summary>Settings from their text.</summary>
    /// <exception cref="FormatException">It is not settings this build reads, saying why.</exception>
    public static UiSettings Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssUi", out JsonElement version)
                || !version.TryGetInt32(out int number))
            {
                throw new FormatException("it does not say which version of interface settings it is (\"abyssUi\")");
            }

            if (number < 1 || number > CurrentVersion)
            {
                throw new FormatException($"it is version {number}, and this build reads up to {CurrentVersion}");
            }

            var settings = new UiSettings();
            if (root.TryGetProperty("theme", out JsonElement theme) && theme.ValueKind != JsonValueKind.Null)
            {
                settings.Theme = theme.GetProperty("css").GetString() is { Length: > 0 } path
                    ? path
                    : throw new FormatException("its theme names no file");
                settings.ThemeId = theme.TryGetProperty("guid", out JsonElement id) ? AssetGuid.Parse(id.GetString()) : AssetGuid.None;
            }

            if (root.TryGetProperty("reference", out JsonElement reference))
            {
                settings.ReferenceWidth = Positive(reference.GetProperty("width").GetSingle(), "width");
                settings.ReferenceHeight = Positive(reference.GetProperty("height").GetSingle(), "height");
                settings.MatchHeight = Math.Clamp(reference.GetProperty("matchHeight").GetSingle(), 0f, 1f);
                settings.Scaled = reference.GetProperty("scaled").GetBoolean();
            }

            return settings;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new FormatException($"it is not interface settings: {refused.Message}", refused);
        }
    }

    private static float Positive(float value, string what) =>
        value > 0f && float.IsFinite(value) ? value : throw new FormatException($"its reference {what} is {value.ToString(CultureInfo.InvariantCulture)}, and a screen is wider and higher than nothing");

    /// <summary>The theme as the engine is told it: <c>{"css":"ui/theme.css","guid":"..."}</c>, or <c>null</c> for none.</summary>
    public string ThemeJson()
    {
        if (Theme is null)
        {
            return "null";
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            WriteTheme(writer);
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private void WriteTheme(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("css", Theme);
        if (ThemeId.Known)
        {
            writer.WriteString("guid", ThemeId.ToString());
        }

        writer.WriteEndObject();
    }

    /// <summary>The settings as their file holds them.</summary>
    public string ToJson()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssUi", CurrentVersion);
            writer.WritePropertyName("theme");
            if (Theme is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                WriteTheme(writer);
            }

            writer.WriteStartObject("reference");
            writer.WriteNumber("width", ReferenceWidth);
            writer.WriteNumber("height", ReferenceHeight);
            writer.WriteNumber("matchHeight", MatchHeight);
            writer.WriteBoolean("scaled", Scaled);
            writer.WriteEndObject();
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
    public UiSettings Copy() => (UiSettings)MemberwiseClone();
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Styles every document by the game's theme and lays them out for its reference resolution:
    /// what the editor tells the world as Project Settings changes them, and a game as it starts.
    /// </summary>
    /// <exception cref="AbyssException">The engine cannot read the theme's name, saying why; it keeps the one it had.</exception>
    public void UseUiSettings(UiSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ThrowIfDisposed();

        SetUiTheme(settings.ThemeJson());
        SetUiReference(settings.ReferenceWidth, settings.ReferenceHeight, settings.MatchHeight, settings.Scaled);
    }
}
