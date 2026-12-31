using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Abyss.Core;
using Abyss.Editor.ViewModels;
using ModelContextProtocol;

namespace Abyss.Editor.Agents;

/// <summary>
/// One import setting of an asset as the agent tools name it: a row of its Inspector, named by its label in
/// camelCase (<c>Filter Mode</c> is <c>filterMode</c>), its value as the row shows it, and what it may be set to.
/// </summary>
/// <typeparam name="T">What the Inspector edits it through.</typeparam>
internal sealed class AssetSetting<T>
{
    /// <summary>What it is called: its Inspector row's label in camelCase.</summary>
    public required string Name { get; init; }

    /// <summary>Whether the Inspector shows it, and it means something, as the asset's other settings are now.</summary>
    public Func<T, bool> Means { get; init; } = static _ => true;

    /// <summary>When it means something, said where one is given that does not: <c>only for a sprite</c>.</summary>
    public string When { get; init; } = string.Empty;

    /// <summary>Its value now.</summary>
    public required Func<T, JsonNode?> Read { get; init; }

    /// <summary>What it may be set to: the values it takes, or the range a number is in; null for true or false.</summary>
    public required Func<T, JsonNode?> Options { get; init; }

    /// <summary>Sets it to a value given; one it may not be set to is refused, saying what it may.</summary>
    public required Action<T, JsonElement> Write { get; init; }
}

/// <summary>
/// The import settings of a texture, a model and a sound clip, each in the order its Inspector shows them, which
/// is the order they are set in: a texture's type first, as choosing one sets the mipmaps and wrap it starts with.
/// </summary>
/// <remarks>
/// A value that names a choice is written as the choice's name in camelCase, <c>normalMap</c>, and read whatever its
/// case and with any spaces, dashes or underscores, so the word a sidecar or the Inspector says it by is taken too.
/// </remarks>
internal static class AssetSettings
{
    /// <summary>A texture's settings: its Texture, Mipmaps, Sampling and Size and Compression sections.</summary>
    public static IReadOnlyList<AssetSetting<ImportViewModel>> Texture { get; } =
    [
        Choice<ImportViewModel, ImportTextureType>("textureType", ImportViewModel.TypeOptions, image => image.TextureType, (image, type) => image.TextureType = type),
        Choice<ImportViewModel, ImportShape>(
            "textureShape",
            ImportViewModel.ShapeOptions,
            image => image.Shape,
            (image, shape) => image.Shape = shape,
            image => image.ShowsShape,
            "only for a texture of the default or singleChannel type"),
        Whole<ImportViewModel>(
            "columns",
            1,
            (int)ImportSettings.MostSlicesAcross,
            image => (int)image.Columns,
            (image, count) => image.Columns = (uint)count,
            Cut,
            "only for a 3D texture, textureShape volume, cut from its image"),
        Whole<ImportViewModel>(
            "rows",
            1,
            (int)ImportSettings.MostSlicesAcross,
            image => (int)image.Rows,
            (image, count) => image.Rows = (uint)count,
            Cut,
            "only for a 3D texture, textureShape volume, cut from its image"),
        Choice<ImportViewModel, SpriteMode>(
            "spriteMode",
            ImportViewModel.SpriteModeOptions,
            image => image.SpriteMode,
            (image, mode) => image.SpriteMode = mode,
            image => image.ShowsSpriteMode,
            "only for a texture of the sprite type"),
        Positive<ImportViewModel>(
            "pixelsPerUnit",
            image => image.PixelsPerUnit,
            (image, pixels) => image.PixelsPerUnit = pixels,
            image => image.ShowsSpriteMode,
            "only for a texture of the sprite type"),
        Switch<ImportViewModel>(
            "srgb",
            image => image.Srgb,
            (image, srgb) => image.Srgb = srgb,
            image => image.ShowsSrgb,
            "only for a texture of the default, sprite or cubemap type: a normal map's and a single channel's numbers are never color"),
        Switch<ImportViewModel>(
            "generateMipmaps",
            image => image.GenerateMipmaps,
            (image, mipmaps) => image.GenerateMipmaps = mipmaps,
            image => !Volume(image),
            "not for a 3D texture"),
        Choice<ImportViewModel, ImportMipFilter>(
            "mipmapFiltering",
            ImportViewModel.MipFilterOptions,
            image => image.MipFilter,
            (image, filter) => image.MipFilter = filter,
            image => !Volume(image) && !Cube(image) && image.GenerateMipmaps,
            "only while generateMipmaps is on, and not for a 3D texture or a cubemap"),
        Choice<ImportViewModel, ImportFilter>("filterMode", ImportViewModel.FilterOptions, image => image.FilterShown, (image, filter) => image.Filter = filter),
        Whole<ImportViewModel>(
            "anisoLevel",
            1,
            16,
            image => image.Aniso,
            (image, level) => image.Aniso = level,
            image => !Volume(image) && image.FilterShown != ImportFilter.Point,
            "not with filterMode point, nor for a 3D texture"),
        Choice<ImportViewModel, TextureWrapMode>(
            "wrapMode",
            ImportViewModel.WrapModeOptions,
            image => image.WrapMode,
            (image, mode) => image.WrapMode = mode,
            image => !Cube(image),
            "not for a cubemap"),
        Choice<ImportViewModel, ImportWrap>(
            "wrapU",
            ImportViewModel.WrapOptions,
            image => image.WrapShown,
            (image, wrap) => image.Wrap = wrap,
            PerAxis,
            "only while wrapMode is perAxis"),
        Choice<ImportViewModel, ImportWrap>(
            "wrapV",
            ImportViewModel.WrapOptions,
            image => image.WrapVShown,
            (image, wrap) => image.WrapV = wrap,
            PerAxis,
            "only while wrapMode is perAxis"),
        Size<ImportViewModel>(
            "maxSize",
            ImportSettings.MaxSizes,
            image => image.MaxSize,
            (image, size) => image.MaxSize = size,
            image => !Volume(image),
            "not for a 3D texture"),
        Choice<ImportViewModel, ImportCompression>(
            "compression",
            ImportViewModel.CompressionOptions,
            image => image.Compression,
            (image, compression) => image.Compression = compression,
            Sized,
            "not for a 3D texture or a cubemap"),
    ];

    /// <summary>A model's settings: its Model tab's Scene, Geometry and Baking sections, and its Animation tab's switch.</summary>
    public static IReadOnlyList<AssetSetting<ImportViewModel>> Model { get; } =
    [
        Positive<ImportViewModel>("scaleFactor", model => model.ScaleFactor, (model, scale) => model.ScaleFactor = scale),
        Switch<ImportViewModel>("bakeAxisConversion", model => model.ConvertAxes, (model, convert) => model.ConvertAxes = convert),
        Switch<ImportViewModel>("preserveHierarchy", model => model.PreserveHierarchy, (model, preserve) => model.PreserveHierarchy = preserve),
        Switch<ImportViewModel>("castShadows", model => model.CastShadows, (model, casts) => model.CastShadows = casts),
        Switch<ImportViewModel>("receiveShadows", model => model.ReceiveShadows, (model, receives) => model.ReceiveShadows = receives),
        Switch<ImportViewModel>("importCameras", model => model.ImportCameras, (model, cameras) => model.ImportCameras = cameras),
        Choice<ImportViewModel, ImportIndexFormat>(
            "indexFormat",
            ImportViewModel.IndexFormatOptions,
            model => model.IndexFormat,
            (model, format) => model.IndexFormat = format,
            word: format => format.ToString().ToLowerInvariant()),
        Choice<ImportViewModel, ImportNormals>("normals", ImportViewModel.NormalsOptions, model => model.Normals, (model, normals) => model.Normals = normals),
        Whole<ImportViewModel>(
            "smoothingAngle",
            0,
            180,
            model => model.SmoothingAngle,
            (model, degrees) => model.SmoothingAngle = degrees,
            model => model.SmoothingApplies,
            "only with normals calculate"),
        Choice<ImportViewModel, ImportTangents>(
            "tangents",
            ImportViewModel.TangentsOptions,
            model => model.Tangents,
            (model, tangents) => model.Tangents = tangents,
            model => model.TangentsApply,
            "not with normals none"),
        Switch<ImportViewModel>("importBlendShapes", model => model.ImportBlendShapes, (model, shapes) => model.ImportBlendShapes = shapes),
        Choice<ImportViewModel, ImportShapeNormals>(
            "blendShapeNormals",
            ImportViewModel.BlendShapeNormalsOptions,
            model => model.BlendShapeNormals,
            (model, normals) => model.BlendShapeNormals = normals,
            model => model.BlendShapeNormalsApply,
            "only with importBlendShapes on and normals not none"),
        new AssetSetting<ImportViewModel>
        {
            Name = "bakers",
            Means = static model => model.Bakers.Count > 0,
            When = "only where a package of the game bakes models, and none does",
            Read = static model => new JsonArray([.. model.Bakers.Where(baker => model.IsBaked(baker.Name)).Select(baker => (JsonNode?)baker.Name)]),
            Options = static model => new JsonArray([.. model.Bakers.Select(baker => (JsonNode?)baker.Name)]),
            Write = static (model, given) =>
            {
                List<string> named = given.ValueKind == JsonValueKind.Array && given.EnumerateArray().All(each => each.ValueKind == JsonValueKind.String)
                    ? [.. given.EnumerateArray().Select(each => each.GetString()!)]
                    : throw new McpException($"bakers is a list of the bakers' names, such as [\"{model.Bakers[0].Name}\"], not {given.GetRawText()}");
                if (named.FirstOrDefault(name => !model.Bakers.Any(baker => baker.Name == name)) is { } unknown)
                {
                    throw new McpException($"there is no baker named '{unknown}': the game's are {string.Join(", ", model.Bakers.Select(baker => baker.Name))}");
                }

                foreach (BakerInfo baker in model.Bakers)
                {
                    model.SetBaked(baker.Name, named.Contains(baker.Name, StringComparer.Ordinal));
                }
            },
        },
        Switch<ImportViewModel>("importAnimation", model => model.ImportAnimation, (model, imported) => model.ImportAnimation = imported),
    ];

    /// <summary>A sound clip's settings.</summary>
    public static IReadOnlyList<AssetSetting<AudioClipViewModel>> Audio { get; } =
    [
        Switch<AudioClipViewModel>("forceToMono", clip => clip.ForceToMono, (clip, mono) => clip.ForceToMono = mono),
        Choice<AudioClipViewModel, AudioLoadType>("loadType", AudioClipViewModel.LoadTypes, clip => clip.LoadType, (clip, type) => clip.LoadType = type),
        Choice<AudioClipViewModel, AudioCompression>("compressionFormat", AudioClipViewModel.Compressions, clip => clip.Compression, (clip, compression) => clip.Compression = compression),
        Whole<AudioClipViewModel>(
            "quality",
            AudioEncoding.LeastQuality,
            AudioEncoding.MostQuality,
            clip => clip.Quality,
            (clip, quality) => clip.Quality = quality,
            clip => clip.Compression == AudioCompression.Vorbis,
            "only with compressionFormat vorbis"),
        Choice<AudioClipViewModel, bool>(
            "sampleRateSetting",
            AudioClipViewModel.RateSettings,
            clip => clip.OverridesSampleRate,
            (clip, overrides) => clip.OverridesSampleRate = overrides,
            word: overrides => overrides ? "override" : "preserve"),
        Size<AudioClipViewModel>(
            "sampleRate",
            [.. AudioClipViewModel.SampleRates.Select(rate => (uint)rate)],
            clip => (uint)clip.SampleRate,
            (clip, rate) => clip.SampleRate = (int)rate,
            clip => clip.OverridesSampleRate,
            "only with sampleRateSetting override"),
    ];

    /// <summary>Whether a texture's Size and Compression are its own and each platform's: not a 3D texture's or a cubemap's, which have none.</summary>
    public static bool Sized(ImportViewModel image) => !Volume(image) && !Cube(image);

    /// <summary>
    /// Each platform's Max Size and Compression, and a phone's Format, as the tabs of a texture's Size and Compression
    /// show them: the Default's on a platform whose override is off.
    /// </summary>
    public static JsonObject PlatformsOf(ImportViewModel image)
    {
        var platforms = new JsonObject();
        foreach (TexturePlatform platform in Enum.GetValues<TexturePlatform>())
        {
            var tab = new JsonObject
            {
                ["override"] = image.Overridden(platform),
                ["maxSize"] = image.MaxSizeOn(platform),
                ["compression"] = Word(image.CompressionOn(platform)),
            };

            if (TexturePlatforms.IsPhone(platform))
            {
                tab["format"] = Word(image.FormatOn(platform));
            }

            platforms[Word(platform)] = tab;
        }

        return platforms;
    }

    /// <summary>What a platform's settings may be set to.</summary>
    public static JsonObject PlatformOptions => new()
    {
        ["maxSize"] = new JsonArray([.. ImportSettings.MaxSizes.Select(size => (JsonNode?)size)]),
        ["compression"] = Words(ImportViewModel.CompressionOptions, Word),
        ["format"] = Words(ImportViewModel.FormatOptions, Word),
    };

    /// <summary>
    /// Sets platforms' settings, <c>{"android": {"override": true, "maxSize": 1024}}</c>: a platform's own Max Size,
    /// Compression and Format only while its override is on, which may be turned on with them.
    /// </summary>
    public static void SetPlatforms(ImportViewModel image, JsonElement given)
    {
        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"platforms is an object of platforms, such as {{\"android\": {{\"override\": true, \"maxSize\": 1024}}}}, not {given.GetRawText()}");
        }

        foreach (JsonProperty each in given.EnumerateObject())
        {
            TexturePlatform platform = Enum.GetValues<TexturePlatform>().FirstOrDefault(platform => Same(Word(platform), each.Name), (TexturePlatform)(-1));
            if (!Enum.IsDefined(platform))
            {
                throw new McpException($"there is no platform '{each.Name}': they are {string.Join(", ", Enum.GetValues<TexturePlatform>().Select(Word))}");
            }

            SetPlatform(image, platform, each.Value);
        }
    }

    private static void SetPlatform(ImportViewModel image, TexturePlatform platform, JsonElement given)
    {
        string name = Word(platform);
        if (given.ValueKind != JsonValueKind.Object)
        {
            throw new McpException($"{name} is an object of override, maxSize, compression{(TexturePlatforms.IsPhone(platform) ? " and format" : string.Empty)}, not {given.GetRawText()}");
        }

        string[] keys = TexturePlatforms.IsPhone(platform) ? ["override", "maxSize", "compression", "format"] : ["override", "maxSize", "compression"];
        Dictionary<string, JsonElement> asked = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty each in given.EnumerateObject())
        {
            asked[keys.FirstOrDefault(key => key.Equals(each.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpException($"{name} has no setting {each.Name}: it has {string.Join(", ", keys)}")] = each.Value;
        }

        if (asked.TryGetValue("override", out JsonElement on))
        {
            image.SetOverridden(platform, Flag($"{name}.override", on));
        }

        foreach (string key in keys.Skip(1).Where(asked.ContainsKey))
        {
            if (!image.Overridden(platform))
            {
                throw new McpException($"{name}'s {key} is the Default's while its override is off: give \"override\": true with it");
            }

            JsonElement value = asked[key];
            switch (key)
            {
                case "maxSize":
                    image.SetMaxSizeOn(platform, OneOf($"{name}.maxSize", ImportSettings.MaxSizes, value));
                    break;
                case "compression":
                    image.SetCompressionOn(platform, Pick($"{name}.compression", ImportViewModel.CompressionOptions, value, Word));
                    break;
                default:
                    ImportFormat format = Pick($"{name}.format", ImportViewModel.FormatOptions, value, Word);
                    if (image.CompressionOn(platform) == ImportCompression.Uncompressed)
                    {
                        throw new McpException($"{name}'s format is no block while its compression is uncompressed");
                    }

                    image.SetFormatOn(platform, format);
                    break;
            }
        }
    }

    /// <summary>The name a choice is given: camelCase, <c>normalMap</c>.</summary>
    public static string Word<TValue>(TValue value)
        where TValue : struct =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString()!);

    /// <summary>Whether a word given names <paramref name="word"/>: whatever its case, and with any spaces, dashes or underscores.</summary>
    public static bool Same(string word, string given) =>
        string.Equals(Bare(word), Bare(given), StringComparison.OrdinalIgnoreCase);

    /// <summary>A word without its spaces, dashes and underscores, which a word with them, alpha_to_coverage, is given by too.</summary>
    private static string Bare(string word) => string.Concat(word.Where(letter => letter is not (' ' or '-' or '_')));

    private static bool Volume(ImportViewModel image) => image.ShowsShape && image.Shape == ImportShape.Volume;

    private static bool Cube(ImportViewModel image) => image.TextureType == ImportTextureType.Cubemap;

    private static bool PerAxis(ImportViewModel image) => !Cube(image) && image.WrapMode == TextureWrapMode.PerAxis;

    /// <summary>Whether a 3D texture is cut from its image's grid: one a noise texture makes is made as deep as it says.</summary>
    private static bool Cut(ImportViewModel image) => Volume(image) && image.Noise is null;

    private static JsonArray Words<TValue>(IEnumerable<TValue> options, Func<TValue, string> word) =>
        new([.. options.Select(option => (JsonNode?)word(option))]);

    private static AssetSetting<T> Choice<T, TValue>(
        string name,
        IReadOnlyList<TValue> options,
        Func<T, TValue> read,
        Action<T, TValue> write,
        Func<T, bool>? means = null,
        string when = "",
        Func<TValue, string>? word = null)
        where TValue : struct
    {
        Func<TValue, string> said = word ?? Word;
        return new AssetSetting<T>
        {
            Name = name,
            Means = means ?? (static _ => true),
            When = when,
            Read = target => said(read(target)),
            Options = _ => Words(options, said),
            Write = (target, given) => write(target, Pick(name, options, given, said)),
        };
    }

    /// <summary>The choice of <paramref name="options"/> a word given names; another is refused, saying which there are.</summary>
    private static TValue Pick<TValue>(string name, IReadOnlyList<TValue> options, JsonElement given, Func<TValue, string> word)
        where TValue : struct
    {
        if (given.ValueKind == JsonValueKind.String && given.GetString() is { } text)
        {
            foreach (TValue option in options)
            {
                if (Same(word(option), text))
                {
                    return option;
                }
            }
        }

        throw new McpException($"{name} is one of {string.Join(", ", options.Select(word))}, not {given.GetRawText()}");
    }

    private static AssetSetting<T> Switch<T>(string name, Func<T, bool> read, Action<T, bool> write, Func<T, bool>? means = null, string when = "") => new()
    {
        Name = name,
        Means = means ?? (static _ => true),
        When = when,
        Read = target => read(target),
        Options = static _ => null,
        Write = (target, given) => write(target, Flag(name, given)),
    };

    private static bool Flag(string name, JsonElement given) => given.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new McpException($"{name} is true or false, not {given.GetRawText()}"),
    };

    private static AssetSetting<T> Whole<T>(string name, int least, int most, Func<T, int> read, Action<T, int> write, Func<T, bool>? means = null, string when = "") => new()
    {
        Name = name,
        Means = means ?? (static _ => true),
        When = when,
        Read = target => read(target),
        Options = _ => new JsonObject { ["min"] = least, ["max"] = most },
        Write = (target, given) => write(
            target,
            given.ValueKind == JsonValueKind.Number && given.TryGetInt32(out int count) && count >= least && count <= most
                ? count
                : throw new McpException(string.Create(CultureInfo.InvariantCulture, $"{name} is a whole number from {least} to {most}, not {given.GetRawText()}"))),
    };

    private static AssetSetting<T> Positive<T>(string name, Func<T, float> read, Action<T, float> write, Func<T, bool>? means = null, string when = "") => new()
    {
        Name = name,
        Means = means ?? (static _ => true),
        When = when,
        Read = target => read(target),
        Options = static _ => new JsonObject { ["above"] = 0 },
        Write = (target, given) => write(
            target,
            given.ValueKind == JsonValueKind.Number && given.TryGetSingle(out float number) && float.IsFinite(number) && number > 0f
                ? number
                : throw new McpException($"{name} is a number greater than zero, not {given.GetRawText()}")),
    };

    private static AssetSetting<T> Size<T>(string name, IReadOnlyList<uint> options, Func<T, uint> read, Action<T, uint> write, Func<T, bool>? means = null, string when = "") => new()
    {
        Name = name,
        Means = means ?? (static _ => true),
        When = when,
        Read = target => read(target),
        Options = _ => new JsonArray([.. options.Select(option => (JsonNode?)option)]),
        Write = (target, given) => write(target, OneOf(name, options, given)),
    };

    /// <summary>The number of <paramref name="options"/> given; another is refused, saying which there are.</summary>
    private static uint OneOf(string name, IReadOnlyList<uint> options, JsonElement given) =>
        given.ValueKind == JsonValueKind.Number && given.TryGetUInt32(out uint number) && options.Contains(number)
            ? number
            : throw new McpException($"{name} is one of {string.Join(", ", options.Select(option => option.ToString(CultureInfo.InvariantCulture)))}, not {given.GetRawText()}");
}
