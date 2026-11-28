using System.Text.Json;

namespace Abyss.Core;

/// <summary>The platforms a texture's import may be overridden for, each a tab beside its Default.</summary>
public enum TexturePlatform
{
    /// <summary>Windows, Linux and macOS, whose GPUs take the same formats.</summary>
    Desktop,

    /// <summary>A game in a browser, whose download its textures' sizes make longer.</summary>
    Web,

    /// <summary>Android's phones and tablets, whose GPUs sample ASTC and no BC format.</summary>
    Android,

    /// <summary>iPhones and iPads, whose GPUs sample ASTC, and the iOS Simulator, which samples no BC format.</summary>
    IOS,
}

/// <summary>The block a texture imported for a phone takes, where its platform's tab names one: its Format.</summary>
public enum ImportFormat : uint
{
    /// <summary>The block its Compression picks: 8x8 at low quality, 4x4 at high, 6x6 at normal, or 4x4 for a normal map, a sprite or a texture drawn by its nearest texel.</summary>
    Automatic = 0,

    /// <summary>ASTC 4x4, eight bits a texel.</summary>
    Astc4x4 = 1,

    /// <summary>ASTC 5x5, 5.12 bits a texel.</summary>
    Astc5x5 = 2,

    /// <summary>ASTC 6x6, 3.56 bits a texel.</summary>
    Astc6x6 = 3,

    /// <summary>ASTC 8x8, two bits a texel.</summary>
    Astc8x8 = 4,
}

/// <summary>Which GPUs a texture is imported for, which decides the formats it can take.</summary>
public enum ImportGpu : uint
{
    /// <summary>A desktop's, and a browser's on one, which sample the BC formats: what the editor draws with.</summary>
    Desktop = 0,

    /// <summary>A phone's or a tablet's, which samples ASTC.</summary>
    Mobile = 1,
}

/// <summary>What a texture is imported for: its platform's GPUs, and the format its platform's tab names.</summary>
/// <remarks>Laid out to match the engine's own <c>ImportTarget</c>, two <c>uint</c>s.</remarks>
/// <param name="Gpu">The GPUs it is imported for.</param>
/// <param name="Format">The block its platform's tab names; a phone's only.</param>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public readonly record struct ImportTarget(ImportGpu Gpu, ImportFormat Format)
{
    /// <summary>A desktop's, the format its Compression picks: every texture the editor draws is imported for it.</summary>
    public static ImportTarget Desktop => default;

    /// <summary>Whether it is a desktop's, which the editor's own imports are.</summary>
    public bool IsDesktop => this == Desktop;
}

/// <summary>What one platform's tab says of a texture in place of its Default: its Size and Compression.</summary>
/// <param name="MaxSize">The longest side it may have there, a power of two from 32 to 8192, or zero for <see cref="ImportSettings.DefaultMaxSize"/>.</param>
/// <param name="Compression">Whether it is block-compressed there, and how well.</param>
/// <param name="Format">The block it takes there, a phone's platform only; <see cref="ImportFormat.Automatic"/> elsewhere.</param>
public readonly record struct TextureOverride(uint MaxSize, ImportCompression Compression, ImportFormat Format = ImportFormat.Automatic)
{
    /// <summary>An override that says what <paramref name="settings"/> say, as its tab's switch turned on starts.</summary>
    public static TextureOverride Of(ImportSettings settings) => new(settings.MaxSize, settings.Compression);
}

/// <summary>
/// A texture's overrides for the platforms it is built for: in place of its Default's Max Size and
/// Compression, each platform's own where its tab's switch is on, and on a phone's platform, Android
/// or iOS, the ASTC block it takes. A texture none overrides is imported for every platform as its
/// Default says, a phone's in the ASTC its Compression picks.
/// </summary>
/// <remarks>
/// Kept in the texture's sidecar with its other settings, in its <c>import</c> block, only where a
/// platform overrides: <c>"platforms": { "android": { "maxSize": 1024, "compression":
/// "highquality", "format": "astc6x6" }, "ios": { ... } }</c>, each of the three left out where it
/// says what nothing said would.
/// </remarks>
/// <param name="Desktop">Windows', Linux's and macOS's, or null for the Default's.</param>
/// <param name="Web">A browser's, or null for the Default's.</param>
/// <param name="Android">An Android phone's, or null for the Default's.</param>
/// <param name="IOS">An iPhone's, or null for the Default's.</param>
public sealed record TexturePlatforms(TextureOverride? Desktop, TextureOverride? Web, TextureOverride? Android, TextureOverride? IOS = null)
{
    /// <summary>A texture no platform overrides.</summary>
    public static TexturePlatforms None { get; } = new(null, null, null);

    /// <summary>Whether no platform overrides it.</summary>
    public bool SaysNothing => Desktop is null && Web is null && Android is null && IOS is null;

    /// <summary>Whether <paramref name="platform"/> is a phone's, Android or iOS, whose GPUs sample ASTC: what its textures are imported for, and its tab names a Format.</summary>
    public static bool IsPhone(TexturePlatform platform) => platform is TexturePlatform.Android or TexturePlatform.IOS;

    /// <summary>What <paramref name="platform"/>'s tab overrides, or null where its switch is off.</summary>
    public TextureOverride? For(TexturePlatform platform) => platform switch
    {
        TexturePlatform.Desktop => Desktop,
        TexturePlatform.Web => Web,
        TexturePlatform.Android => Android,
        _ => IOS,
    };

    /// <summary>These with <paramref name="platform"/>'s override <paramref name="changed"/>; null turns its switch off.</summary>
    public TexturePlatforms With(TexturePlatform platform, TextureOverride? changed) => platform switch
    {
        TexturePlatform.Desktop => this with { Desktop = changed },
        TexturePlatform.Web => this with { Web = changed },
        TexturePlatform.Android => this with { Android = changed },
        _ => this with { IOS = changed },
    };

    /// <summary>How the texture is imported for <paramref name="platform"/>: its Default's settings with its platform's Max Size and Compression where it overrides them.</summary>
    /// <param name="settings">Its Default's settings.</param>
    /// <param name="platform">The platform it is imported for.</param>
    public ImportSettings Apply(ImportSettings settings, TexturePlatform platform) =>
        For(platform) is { } said ? settings with { MaxSize = said.MaxSize, Compression = said.Compression } : settings;

    /// <summary>What the texture is imported for on <paramref name="platform"/>: a phone's GPUs on Android and iOS, its tab's Format with them, and a desktop's elsewhere.</summary>
    public ImportTarget TargetFor(TexturePlatform platform) => IsPhone(platform)
        ? new ImportTarget(ImportGpu.Mobile, For(platform)?.Format ?? ImportFormat.Automatic)
        : ImportTarget.Desktop;

    /// <summary>Writes what it says into a sidecar's import block: nothing where no platform overrides.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        if (SaysNothing)
        {
            return;
        }

        writer.WriteStartObject("platforms");
        foreach (TexturePlatform platform in Enum.GetValues<TexturePlatform>())
        {
            if (For(platform) is not { } said)
            {
                continue;
            }

            writer.WriteStartObject(NameOf(platform));
            if (said.MaxSize != 0)
            {
                writer.WriteNumber("maxSize", said.MaxSize);
            }

            if (said.Compression != ImportCompression.Default)
            {
                writer.WriteString("compression", said.Compression.ToString().ToLowerInvariant());
            }

            if (said.Format != ImportFormat.Automatic)
            {
                writer.WriteString("format", said.Format.ToString().ToLowerInvariant());
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// What a sidecar's import block says of a texture's platforms; <see cref="None"/> where it says
    /// nothing of them. A platform this build does not name, or a value it cannot read, is said in
    /// the notes and left as nothing said, as every other setting a sidecar holds is.
    /// </summary>
    internal static TexturePlatforms Read(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import)
            || import.ValueKind != JsonValueKind.Object
            || !import.TryGetProperty("platforms", out JsonElement platforms))
        {
            return None;
        }

        if (platforms.ValueKind != JsonValueKind.Object)
        {
            notes.Add($"'{relative}' has platforms of {platforms.GetRawText()}, which is not an object, so no platform overrides it");
            return None;
        }

        TexturePlatforms read = None;
        foreach (JsonProperty entry in platforms.EnumerateObject())
        {
            if (!ByName.TryGetValue(entry.Name, out TexturePlatform platform))
            {
                notes.Add($"'{relative}' overrides a platform named {entry.Name}, which this build does not name");
                continue;
            }

            if (entry.Value.ValueKind != JsonValueKind.Object)
            {
                notes.Add($"'{relative}' overrides {entry.Name} with {entry.Value.GetRawText()}, which is not an object");
                continue;
            }

            read = read.With(platform, new TextureOverride(
                MaxSize(entry.Value, relative, entry.Name, notes),
                Word(entry.Value, "compression", ImportCompression.Default, relative, entry.Name, notes),
                IsPhone(platform) ? Word(entry.Value, "format", ImportFormat.Automatic, relative, entry.Name, notes) : ImportFormat.Automatic));
        }

        return read;
    }

    /// <summary>A platform's name as the editor says it, its tab's: Desktop, Web, Android, iOS.</summary>
    public static string Shown(TexturePlatform platform) => platform == TexturePlatform.IOS ? "iOS" : platform.ToString();

    /// <summary>A platform's name in a sidecar: <c>desktop</c>, <c>web</c>, <c>android</c>, <c>ios</c>.</summary>
    public static string NameOf(TexturePlatform platform) => platform.ToString().ToLowerInvariant();

    private static readonly Dictionary<string, TexturePlatform> ByName =
        Enum.GetValues<TexturePlatform>().ToDictionary(NameOf, StringComparer.Ordinal);

    private static uint MaxSize(JsonElement said, string relative, string platform, List<string> notes)
    {
        if (!said.TryGetProperty("maxSize", out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetUInt32(out uint size) && ImportSettings.MaxSizes.Contains(size))
        {
            return size;
        }

        notes.Add($"'{relative}' asks {platform} for a maxSize of {value.GetRawText()}, which is not a power of two from 32 to 8192");
        return 0;
    }

    private static T Word<T>(JsonElement said, string name, T fallback, string relative, string platform, List<string> notes)
        where T : struct, Enum
    {
        if (!said.TryGetProperty(name, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.String
            && Enum.TryParse(value.GetString(), ignoreCase: true, out T parsed)
            && Enum.IsDefined(parsed)
            && !int.TryParse(value.GetString(), out _))
        {
            return parsed;
        }

        notes.Add($"'{relative}' asks {platform} for a {name} of {value.GetRawText()}, which this build does not name");
        return fallback;
    }
}
