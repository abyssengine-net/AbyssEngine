using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>What a noise texture is made of: the kinds of <see cref="Abyss.Core.Noise"/> that tile, by its names, and Curl noise's ways.</summary>
public enum NoiseTextureKind
{
    /// <summary>Smooth hills and hollows: gradients at a lattice's points, blended.</summary>
    Perlin,

    /// <summary>Softer and blockier: a number at each of a lattice's points, blended.</summary>
    Value,

    /// <summary>Cells: bright where a point scattered in each cell is near (Steven Worley's noise).</summary>
    Cellular,

    /// <summary>Perlin noise lifted by Cellular's cells: billows, as clouds have (Perlin-Worley noise).</summary>
    PerlinCellular,

    /// <summary>Ways that swirl and never gather or spread, a way a texel as its red, green and blue: what a Particle Force Field's Vector Field carries particles along.</summary>
    Curl,
}

/// <summary>How a noise texture's octaves add up, as <see cref="Abyss.Core.NoiseFractal"/>'s do.</summary>
public enum NoiseTextureFractal
{
    /// <summary>One octave.</summary>
    None,

    /// <summary>Each octave finer and fainter than the last, summed: fractal Brownian motion.</summary>
    Fbm,

    /// <summary>As fBm, each octave folded into sharp ridges.</summary>
    Ridged,

    /// <summary>As fBm, each octave folded into round heaps: clouds, rolling dunes.</summary>
    Billow,
}

/// <summary>
/// A noise texture's file, <c>.noise</c>: the settings its import makes its texels from, as
/// <c>abyss_core::texture::noise::Noise</c> reads them. A texture of the project like any image, and
/// imported as one; 3D where its Texture Shape is.
/// </summary>
/// <remarks>
/// <b>Seamless whatever it says</b>: each axis holds a whole number of the noise's cells, which wrap,
/// and each octave is a whole number of times finer, so the texture repeats with no seam.
/// </remarks>
public sealed record NoiseFile
{
    /// <summary>The extension of a noise texture's file, with the dot.</summary>
    public const string Extension = ".noise";

    /// <summary>The version of the file this build reads and writes.</summary>
    public const int Format = 1;

    /// <summary>The most texels a flat noise texture may have along a side.</summary>
    public const uint MostFlatSide = 4096;

    /// <summary>The most texels a 3D noise texture may have along a side.</summary>
    public const uint MostVolumeSide = 256;

    /// <summary>The most cells across the texture its first octave may have.</summary>
    public const uint MostFrequency = 64;

    /// <summary>The most octaves a fractal may add up.</summary>
    public const uint MostOctaves = 8;

    /// <summary>What it is made of.</summary>
    public NoiseTextureKind Kind { get; init; } = NoiseTextureKind.Perlin;

    /// <summary>How wide it is, in texels, 1 to <see cref="MostFlatSide"/>; to <see cref="MostVolumeSide"/> for a 3D one.</summary>
    public uint Width { get; init; } = 256;

    /// <summary>How tall it is, in texels, 1 to <see cref="MostFlatSide"/>; to <see cref="MostVolumeSide"/> for a 3D one.</summary>
    public uint Height { get; init; } = 256;

    /// <summary>How deep it is as a 3D texture, in texels, 2 to <see cref="MostVolumeSide"/>; a flat one is a slice of it.</summary>
    public uint Depth { get; init; } = 64;

    /// <summary>Which noise of its kind it is.</summary>
    public uint Seed { get; init; }

    /// <summary>How many cells of its first octave fit across its longest side, 1 to <see cref="MostFrequency"/>.</summary>
    public uint Frequency { get; init; } = 4;

    /// <summary>How its octaves add up.</summary>
    public NoiseTextureFractal Fractal { get; init; } = NoiseTextureFractal.Fbm;

    /// <summary>How many octaves add up, 1 to <see cref="MostOctaves"/>.</summary>
    public uint Octaves { get; init; } = 4;

    /// <summary>How many times finer each octave is than the last: 2, 3 or 4, whole so that each still tiles.</summary>
    public uint Lacunarity { get; init; } = 2;

    /// <summary>How much fainter each octave is than the last, from 0 to 1.</summary>
    public float Gain { get; init; } = 0.5f;

    /// <summary>The value, from 0 to 1, at and below which a texel is black.</summary>
    public float BlackPoint { get; init; }

    /// <summary>The value, from 0 to 1, at and above which a texel is white.</summary>
    public float WhitePoint { get; init; } = 1f;

    /// <summary>Whether it is turned over, black for white.</summary>
    public bool Invert { get; init; }

    /// <summary>A new noise texture's file: Perlin fBm, 256 texels square and 64 deep as a 3D texture.</summary>
    public static string New => new NoiseFile().ToJson();

    /// <summary>The settings <paramref name="json"/> holds, what it does not say as a new file says; null for no noise file of this version.</summary>
    public static NoiseFile? Read(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("abyssNoise", out JsonElement version)
                || !version.TryGetInt32(out int format) || format != Format)
            {
                return null;
            }

            var made = new NoiseFile();
            uint Number(string name, uint otherwise) =>
                root.TryGetProperty(name, out JsonElement value) && value.TryGetUInt32(out uint number) ? number : otherwise;
            float Fraction(string name, float otherwise) =>
                root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : otherwise;
            T Word<T>(string name, T otherwise)
                where T : struct, Enum =>
                root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
                    && Enum.TryParse(value.GetString(), ignoreCase: true, out T word) ? word : otherwise;

            return made with
            {
                Kind = Word("kind", made.Kind),
                Width = Number("width", made.Width),
                Height = Number("height", made.Height),
                Depth = Number("depth", made.Depth),
                Seed = Number("seed", made.Seed),
                Frequency = Number("frequency", made.Frequency),
                Fractal = Word("fractal", made.Fractal),
                Octaves = Number("octaves", made.Octaves),
                Lacunarity = Number("lacunarity", made.Lacunarity),
                Gain = Fraction("gain", made.Gain),
                BlackPoint = Fraction("blackPoint", made.BlackPoint),
                WhitePoint = Fraction("whitePoint", made.WhitePoint),
                Invert = root.TryGetProperty("invert", out JsonElement invert) && invert.ValueKind == JsonValueKind.True,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The file, every setting said, words as the engine reads them.</summary>
    public string ToJson()
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("abyssNoise", Format);
            writer.WriteString("kind", JsonNamingPolicy.CamelCase.ConvertName(Kind.ToString()));
            writer.WriteNumber("width", Width);
            writer.WriteNumber("height", Height);
            writer.WriteNumber("depth", Depth);
            writer.WriteNumber("seed", Seed);
            writer.WriteNumber("frequency", Frequency);
            writer.WriteString("fractal", JsonNamingPolicy.CamelCase.ConvertName(Fractal.ToString()));
            writer.WriteNumber("octaves", Octaves);
            writer.WriteNumber("lacunarity", Lacunarity);
            writer.WriteNumber("gain", Gain);
            writer.WriteNumber("blackPoint", BlackPoint);
            writer.WriteNumber("whitePoint", WhitePoint);
            writer.WriteBoolean("invert", Invert);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + Environment.NewLine;
    }
}
