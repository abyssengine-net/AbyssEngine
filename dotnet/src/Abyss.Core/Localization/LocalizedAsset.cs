using System.Text.Json;

namespace Abyss.Core;

/// <summary>What a localized asset is: the kind of file its default and each language's file are.</summary>
public enum LocalizedKind
{
    /// <summary>An image: a sprite, a UI image, a material's texture.</summary>
    Image,

    /// <summary>A sound clip: a voice-over, a line of a song.</summary>
    Sound,

    /// <summary>A font a stylesheet's <c>@font-face</c> names.</summary>
    Font,
}

/// <summary>A file a localized asset names: by its path, and by its identity, which finds it where it has moved.</summary>
/// <param name="Path">Where it is under the asset root.</param>
/// <param name="Id">Its identity, or <see cref="AssetGuid.None"/>.</param>
public readonly record struct LocalizedFile(string Path, AssetGuid Id);

/// <summary>
/// A localized asset: an image, a sound or a font that is a file for each of a game's languages, as
/// its <c>.localized</c> file names them, its default and a file for each language that has one of
/// its own. Anything that uses it names it as it would name the image, and shows the file of the
/// language the player uses, switching at once as it changes.
/// </summary>
/// <remarks>
/// <para>
/// A language with no file of its own falls back as a string does: <c>pt-BR</c> shows <c>pt</c>'s
/// file where there is one, else the default (<see cref="FileFor"/>).
/// </para>
/// <para>
/// The file is JSON, as a material's is:
/// <code>
/// {
///   "abyssLocalized": 1,
///   "default": "ui/flag.png",
///   "languages": { "ru": "ui/flag-ru.png" },
///   "ids": { "default": "…", "ru": "…" }
/// }
/// </code>
/// </para>
/// </remarks>
public sealed class LocalizedAsset
{
    /// <summary>A localized asset's extension.</summary>
    public const string Extension = ".localized";

    /// <summary>The version of the file this build writes and reads up to.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonWriterOptions Options = new()
    {
        Indented = true,
        NewLine = "\n",
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>A localized asset with <paramref name="default"/> as its default and no language's file.</summary>
    public LocalizedAsset(LocalizedFile @default) => Default = @default;

    /// <summary>What every language with no file of its own shows.</summary>
    public LocalizedFile Default { get; set; }

    /// <summary>Each language's own file, by the language's code.</summary>
    public SortedDictionary<string, LocalizedFile> Languages { get; } = new(StringComparer.Ordinal);

    /// <summary>What it is, by its default's extension; null where that is no image, sound or font.</summary>
    public LocalizedKind? Kind => KindOf(Default.Path);

    /// <summary>Whether a path names a localized asset, by its extension.</summary>
    public static bool Is(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What a file can be the default or a language's file of, by its extension; null for any other.</summary>
    public static LocalizedKind? KindOf(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return TextureImporter.IsImage(path) ? LocalizedKind.Image
            : AudioImport.IsAudio(path) ? LocalizedKind.Sound
            : FontFiles.Is(path) ? LocalizedKind.Font
            : null;
    }

    /// <summary>What a kind is called after "localized": <c>image</c>, <c>sound</c>, <c>font</c>.</summary>
    public static string NameOf(LocalizedKind kind) => kind switch
    {
        LocalizedKind.Image => "image",
        LocalizedKind.Sound => "sound",
        _ => "font",
    };

    /// <summary>
    /// The file a player using <paramref name="language"/> is shown: the first of it and the languages
    /// it falls back to (<see cref="Chain"/>) with a file of its own that is <paramref name="available"/>,
    /// else the default; where the default is not either, any language's file that is, so a game
    /// with a language's pack and not the default's shows something; else the default.
    /// </summary>
    /// <param name="language">The language in use, or null where the game is not localized.</param>
    /// <param name="default">The game's default language.</param>
    /// <param name="available">Whether a file is there to be shown: in a pack mounted, say.</param>
    public string FileFor(string? language, string? @default, Func<string, bool> available)
    {
        ArgumentNullException.ThrowIfNull(available);
        if (language is not null)
        {
            foreach (string code in Chain(language, @default))
            {
                if (Languages.TryGetValue(code, out LocalizedFile own) && available(own.Path))
                {
                    return own.Path;
                }
            }
        }

        if (available(Default.Path))
        {
            return Default.Path;
        }

        return Languages.Values.Select(file => file.Path).FirstOrDefault(available) ?? Default.Path;
    }

    /// <summary>
    /// The languages a string or a file is looked for in for a player using <paramref name="language"/>:
    /// it, each shorter code of it — <c>pt-BR</c>, then <c>pt</c> — then the game's default.
    /// </summary>
    public static IEnumerable<string> Chain(string language, string? @default)
    {
        ArgumentNullException.ThrowIfNull(language);
        for (string code = language; code.Length > 0;)
        {
            yield return code;
            int dash = code.LastIndexOf('-');
            code = dash > 0 ? code[..dash] : string.Empty;
        }

        if (@default is not null && !language.Equals(@default, StringComparison.OrdinalIgnoreCase))
        {
            yield return @default;
        }
    }

    /// <summary>It with each file named where it is now, found by its identity; one that is not found as it was.</summary>
    public LocalizedAsset Resolved(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        LocalizedFile Found(LocalizedFile file) => file with { Path = database.Resolve(file.Id, file.Path) ?? file.Path };
        var resolved = new LocalizedAsset(Found(Default));
        foreach ((string language, LocalizedFile file) in Languages)
        {
            resolved.Languages[language] = Found(file);
        }

        return resolved;
    }

    /// <summary>
    /// Every localized asset of the project <paramref name="database"/> knows, by its path and identity,
    /// each file named where it is now; one that cannot be read is left out, and why is in
    /// <paramref name="problems"/>.
    /// </summary>
    public static List<(string Path, AssetGuid Id, LocalizedAsset Asset)> AllIn(AssetDatabase database, List<string>? problems = null)
    {
        ArgumentNullException.ThrowIfNull(database);
        List<(string, AssetGuid, LocalizedAsset)> found = [];
        foreach ((string path, AssetGuid id) in database.Files.Where(file => Is(file.Path)).OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            try
            {
                string text = File.ReadAllText(database.FileOf(path) ?? System.IO.Path.Combine(database.Root, path));
                found.Add((path, id, Parse(text).Resolved(database)));
            }
            catch (Exception refused) when (refused is FormatException or IOException or UnauthorizedAccessException)
            {
                problems?.Add($"{path} could not be read, so it shows nothing: {refused.Message}");
            }
        }

        return found;
    }

    /// <summary>Why a file cannot be one of its files, or null where it can: of the kind its default is, and no localized asset.</summary>
    public string? WhyNot(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (Is(path))
        {
            return $"{path} is a localized asset itself";
        }

        LocalizedKind? kind = KindOf(path);
        if (kind is null)
        {
            return $"{path} is not an image, a sound or a font";
        }

        return Kind is { } own && own != kind ? $"{path} is a {NameOf(kind.Value)}, and this is a localized {NameOf(own)}" : null;
    }

    /// <summary>Reads a localized asset's file.</summary>
    /// <exception cref="FormatException">It is not one this build reads.</exception>
    public static LocalizedAsset Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("it is not an object");
            }

            if (root.TryGetProperty("abyssLocalized", out JsonElement version) && (!version.TryGetInt32(out int number) || number < 1 || number > CurrentVersion))
            {
                throw new FormatException($"it is version {version}, and this build reads up to {CurrentVersion}");
            }

            JsonElement ids = root.TryGetProperty("ids", out JsonElement found) && found.ValueKind == JsonValueKind.Object ? found : default;
            AssetGuid IdOf(string name) =>
                ids.ValueKind == JsonValueKind.Object && ids.TryGetProperty(name, out JsonElement id) ? AssetGuid.Parse(id.GetString()) : AssetGuid.None;

            string? @default = root.TryGetProperty("default", out JsonElement named) ? named.GetString() : null;
            if (string.IsNullOrEmpty(@default))
            {
                throw new FormatException("it names no default");
            }

            var asset = new LocalizedAsset(new LocalizedFile(@default, IdOf("default")));
            if (root.TryGetProperty("languages", out JsonElement languages))
            {
                foreach (JsonProperty language in languages.EnumerateObject())
                {
                    if (language.Name == "default" || language.Value.GetString() is not { Length: > 0 } path)
                    {
                        throw new FormatException($"its language \"{language.Name}\" names no file");
                    }

                    asset.Languages[language.Name] = new LocalizedFile(path, IdOf(language.Name));
                }
            }

            return asset;
        }
        catch (Exception refused) when (refused is JsonException or InvalidOperationException or FormatException)
        {
            throw new FormatException($"it is not a localized asset: {refused.Message}", refused);
        }
    }

    /// <summary>Its file, as <see cref="Parse"/> reads it; with no identities where <paramref name="ids"/> is false, as a pack keeps it.</summary>
    public string ToJson(bool ids = true)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, Options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssLocalized", CurrentVersion);
            writer.WriteString("default", Default.Path);
            writer.WriteStartObject("languages");
            foreach ((string language, LocalizedFile file) in Languages)
            {
                writer.WriteString(language, file.Path);
            }

            writer.WriteEndObject();
            if (ids && (Default.Id.Known || Languages.Values.Any(file => file.Id.Known)))
            {
                writer.WriteStartObject("ids");
                if (Default.Id.Known)
                {
                    writer.WriteString("default", Default.Id.ToString());
                }

                foreach ((string language, LocalizedFile file) in Languages.Where(file => file.Value.Id.Known))
                {
                    writer.WriteString(language, file.Id.ToString());
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(buffer.ToArray()) + "\n";
    }
}
