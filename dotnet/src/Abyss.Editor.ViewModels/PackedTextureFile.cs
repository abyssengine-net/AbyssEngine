using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>What a packed texture's channels are named by in the Inspector: by what reads them.</summary>
public enum PackedTextureLayout
{
    /// <summary>A standard material's Metallic-Roughness: roughness in green, metallic in blue.</summary>
    MetallicRoughness,

    /// <summary>Occlusion in red as well, which a standard material's Occlusion reads.</summary>
    Orm,

    /// <summary>By their colors alone.</summary>
    Custom,
}

/// <summary>
/// One channel of a packed texture as its file says it: the image it reads, by identity and by path as
/// a material names its textures, which of the image's channels, and whether it is turned over; or a
/// number, where it reads no image.
/// </summary>
public sealed record PackedTextureChannel
{
    /// <summary>The image's identity, which wins over its path; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Id { get; init; }

    /// <summary>The image's path under the asset root, for people to read and where its identity is not known; null for none.</summary>
    public string? Texture { get; init; }

    /// <summary>Which of the image's channels it reads.</summary>
    public PackedChannelSource From { get; init; }

    /// <summary>Whether what it reads is turned over, one less it: smoothness read as roughness.</summary>
    public bool Invert { get; init; }

    /// <summary>What it holds where it reads no image, from 0 to 1.</summary>
    public float Value { get; init; } = 1f;

    /// <summary>Whether it reads an image.</summary>
    public bool Filled => Id.Known || Texture is { Length: > 0 };
}

/// <summary>
/// A packed texture's file, <c>.texture</c>: its four channels, red, green, blue and alpha, each read
/// from a channel of an image of the project or set to a number, which its import makes one texture
/// of, as <c>abyss_core::texture::packed</c> does. A texture of the project like any image, imported as
/// numbers.
/// </summary>
/// <remarks>
/// <b>Imported again as its images change</b>: the cache records each image it was made from; see
/// <see cref="TextureCache"/>.
/// </remarks>
public sealed record PackedTextureFile
{
    /// <summary>The extension of a packed texture's file, with the dot.</summary>
    public const string Extension = ".texture";

    /// <summary>The version of the file this build reads and writes.</summary>
    public const int Format = 1;

    /// <summary>The names of its channels, in their order.</summary>
    public static IReadOnlyList<string> ChannelNames { get; } = ["Red", "Green", "Blue", "Alpha"];

    /// <summary>What its channels are named by in the Inspector.</summary>
    public PackedTextureLayout Layout { get; init; }

    /// <summary>Its red channel.</summary>
    public PackedTextureChannel Red { get; init; } = new();

    /// <summary>Its green channel.</summary>
    public PackedTextureChannel Green { get; init; } = new();

    /// <summary>Its blue channel.</summary>
    public PackedTextureChannel Blue { get; init; } = new();

    /// <summary>Its alpha channel.</summary>
    public PackedTextureChannel Alpha { get; init; } = new();

    /// <summary>Its channels, red, green, blue and alpha.</summary>
    public IReadOnlyList<PackedTextureChannel> Channels => [Red, Green, Blue, Alpha];

    /// <summary>A new packed texture's file: a metallic-roughness texture of ones, which a material's numbers then say alone.</summary>
    public static string New => new PackedTextureFile().ToJson();

    /// <summary>Whether <paramref name="path"/> names a packed texture's file.</summary>
    public static bool IsPacked(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a channel may read <paramref name="path"/>: an image of the project read as one, not one
    /// itself made on import, a noise or a packed texture, nor a cubemap.
    /// </summary>
    public static bool Readable(string path, AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(database);
        return TextureImporter.IsImage(path) && !IsPacked(path) && !path.EndsWith(NoiseFile.Extension, StringComparison.OrdinalIgnoreCase)
            && database.SettingsOf(path).TextureType != ImportTextureType.Cubemap;
    }

    /// <summary>
    /// A packed texture of <paramref name="images"/>, each in the channel its name says it is for - its
    /// roughness in green, its smoothness or gloss in green turned over, its metallic in blue, its
    /// occlusion or AO in red - and the rest in the first free of green, blue, red and alpha; laid out
    /// for what reads them.
    /// </summary>
    /// <param name="images">Up to four images, by path under the asset root, with their identities.</param>
    public static PackedTextureFile Guessed(IReadOnlyList<(string Path, AssetGuid Id)> images)
    {
        ArgumentNullException.ThrowIfNull(images);

        var channels = new PackedTextureChannel?[4];
        var left = new List<(string Path, AssetGuid Id)>();
        bool occlusion = false;
        foreach ((string path, AssetGuid id) in images)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            string[] words = name.Split(['_', '-', ' ', '.'], StringSplitOptions.RemoveEmptyEntries);
            (int at, bool invert) = name switch
            {
                _ when name.Contains("rough", StringComparison.Ordinal) => (1, false),
                _ when name.Contains("smooth", StringComparison.Ordinal) || name.Contains("gloss", StringComparison.Ordinal) => (1, true),
                _ when name.Contains("metal", StringComparison.Ordinal) => (2, false),
                _ when name.Contains("occlusion", StringComparison.Ordinal) || words.Contains("ao") => (0, false),
                _ => (-1, false),
            };

            if (at < 0 || channels[at] is not null)
            {
                left.Add((path, id));
                continue;
            }

            occlusion |= at == 0;
            channels[at] = new PackedTextureChannel { Id = id, Texture = path, Invert = invert };
        }

        int[] freeFirst = [1, 2, 0, 3];
        foreach ((string path, AssetGuid id) in left)
        {
            int free = freeFirst.Where(at => channels[at] is null).DefaultIfEmpty(-1).First();
            if (free >= 0)
            {
                channels[free] = new PackedTextureChannel { Id = id, Texture = path };
            }
        }

        PackedTextureLayout layout = occlusion ? PackedTextureLayout.Orm
            : channels[0] is null && channels[3] is null ? PackedTextureLayout.MetallicRoughness
            : PackedTextureLayout.Custom;
        return new PackedTextureFile
        {
            Layout = layout,
            Red = channels[0] ?? new(),
            Green = channels[1] ?? new(),
            Blue = channels[2] ?? new(),
            Alpha = channels[3] ?? new(),
        };
    }

    /// <summary>
    /// What a packed texture of images named <paramref name="names"/> is called: the start their names
    /// share, and what it is laid out for, <c>Road_MetallicRoughness</c>; null where they share none.
    /// </summary>
    public static string? NameOf(IReadOnlyList<string> names, PackedTextureLayout layout)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count == 0)
        {
            return null;
        }

        string shared = names[0];
        foreach (string name in names.Skip(1))
        {
            int same = 0;
            while (same < shared.Length && same < name.Length && char.ToLowerInvariant(shared[same]) == char.ToLowerInvariant(name[same]))
            {
                same++;
            }

            shared = shared[..same];
        }

        // A single image's whole name says what it is already.
        if (names.Count == 1)
        {
            int cut = shared.LastIndexOfAny(['_', '-', ' ', '.']);
            shared = cut > 0 ? shared[..cut] : shared;
        }

        shared = shared.TrimEnd('_', '-', ' ', '.');
        string kind = layout switch
        {
            PackedTextureLayout.MetallicRoughness => "MetallicRoughness",
            PackedTextureLayout.Orm => "ORM",
            _ => "Packed",
        };
        return shared.Length > 0 ? $"{shared}_{kind}" : null;
    }

    /// <summary>What reads the channel at <paramref name="index"/> in <paramref name="layout"/>, or null where nothing does by name.</summary>
    public static string? RoleOf(PackedTextureLayout layout, int index) => (layout, index) switch
    {
        (PackedTextureLayout.Orm, 0) => "Occlusion",
        (PackedTextureLayout.MetallicRoughness or PackedTextureLayout.Orm, 1) => "Roughness",
        (PackedTextureLayout.MetallicRoughness or PackedTextureLayout.Orm, 2) => "Metallic",
        _ => null,
    };

    /// <summary>The file with its channel at <paramref name="index"/> - 0 red to 3 alpha - <paramref name="channel"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is no channel's.</exception>
    public PackedTextureFile With(int index, PackedTextureChannel channel) => index switch
    {
        0 => this with { Red = channel },
        1 => this with { Green = channel },
        2 => this with { Blue = channel },
        3 => this with { Alpha = channel },
        _ => throw new ArgumentOutOfRangeException(nameof(index), index, "a packed texture's channels are 0 to 3"),
    };

    /// <summary>
    /// Its channels as its import reads them: each image found as <paramref name="database"/> finds
    /// what a material names, by its identity first, as its whole path on the disk.
    /// </summary>
    public IReadOnlyList<PackedChannel> Resolved(AssetDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);

        // An image found by neither is still named, so its import says it is missing.
        return [.. Channels.Select(channel => new PackedChannel(
            channel.Filled ? database.OnDisk(database.Resolve(channel.Id, channel.Texture) ?? channel.Texture ?? channel.Id.ToString()) : null,
            channel.From,
            channel.Invert,
            channel.Value))];
    }

    /// <summary>What <paramref name="json"/> holds, what it does not say as a new file says; null for no packed texture's file of this version.</summary>
    public static PackedTextureFile? Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssPackedTexture", out JsonElement version)
                || !version.TryGetInt32(out int format) || format != Format)
            {
                return null;
            }

            var made = new PackedTextureFile();
            PackedTextureChannel Channel(string name)
            {
                var channel = new PackedTextureChannel();
                if (!root.TryGetProperty(name, out JsonElement held) || held.ValueKind != JsonValueKind.Object)
                {
                    return channel;
                }

                return channel with
                {
                    Id = held.TryGetProperty("id", out JsonElement id) && id.ValueKind == JsonValueKind.String ? AssetGuid.Parse(id.GetString()) : AssetGuid.None,
                    Texture = held.TryGetProperty("texture", out JsonElement texture) && texture.ValueKind == JsonValueKind.String ? texture.GetString() : null,
                    From = Word(held, "from", channel.From),
                    Invert = held.TryGetProperty("invert", out JsonElement invert) && invert.ValueKind == JsonValueKind.True,
                    Value = held.TryGetProperty("value", out JsonElement value) && value.ValueKind == JsonValueKind.Number ? Math.Clamp(value.GetSingle(), 0f, 1f) : channel.Value,
                };
            }

            return made with
            {
                Layout = Word(root, "layout", made.Layout),
                Red = Channel("red"),
                Green = Channel("green"),
                Blue = Channel("blue"),
                Alpha = Channel("alpha"),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The file, each channel's image by identity and path where it reads one, words as the editor reads them.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssPackedTexture", Format);
            writer.WriteString("layout", JsonNamingPolicy.CamelCase.ConvertName(Layout.ToString()));
            for (int index = 0; index < ChannelNames.Count; index++)
            {
                PackedTextureChannel channel = Channels[index];
                writer.WriteStartObject(JsonNamingPolicy.CamelCase.ConvertName(ChannelNames[index]));
                if (channel.Id.Known)
                {
                    writer.WriteString("id", channel.Id.ToString());
                }

                if (channel.Texture is { Length: > 0 } texture)
                {
                    writer.WriteString("texture", texture);
                }

                writer.WriteString("from", JsonNamingPolicy.CamelCase.ConvertName(channel.From.ToString()));
                writer.WriteBoolean("invert", channel.Invert);
                writer.WriteNumber("value", channel.Value);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + Environment.NewLine;
    }

    private static T Word<T>(JsonElement held, string name, T otherwise)
        where T : struct, Enum =>
        held.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            && Enum.TryParse(value.GetString(), ignoreCase: true, out T word) && Enum.IsDefined(word) ? word : otherwise;
}
