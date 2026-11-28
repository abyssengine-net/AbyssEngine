using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// How a sound clip is kept, as its import settings say: what its inspector's settings set, and
/// what the editor tells the world it plays a project in, and the pack it is built into.
/// </summary>
/// <remarks>
/// Kept in the clip's sidecar, in its <c>import</c> block: <c>"loadType": "Streaming"</c>, and how it is
/// encoded on import (<c>"compression": "Vorbis"</c>, <c>"quality": 40</c>, <c>"sampleRate": 22050</c>,
/// <c>"forceToMono": true</c>), each only where it differs from the default.
/// </remarks>
/// <param name="LoadType">How it is kept once loaded.</param>
/// <param name="Encoding">How it is encoded as it is imported.</param>
public sealed record AudioImport(AudioLoadType LoadType, AudioEncoding Encoding)
{
    /// <summary>A clip kept as <paramref name="loadType"/> says, played as its file encodes it.</summary>
    public AudioImport(AudioLoadType loadType)
        : this(loadType, AudioEncoding.Default)
    {
    }

    /// <summary>What a clip nobody configured has: decoded whole as it loads, as its file encodes it.</summary>
    public static AudioImport Default { get; } = new(AudioLoadType.DecompressOnLoad);

    /// <summary>Whether it says nothing a clip nobody configured does not.</summary>
    public bool SaysNothing => this == Default;

    /// <summary>What the engine plays the clip with.</summary>
    public AudioSettings Settings => new() { LoadType = LoadType };

    /// <summary>The extensions of the files the engine plays as sound, lower case with their dot.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".wav", ".ogg", ".mp3", ".flac"];

    /// <summary>Whether a path is a sound clip's, by its extension.</summary>
    public static bool IsAudio(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>Writes what it says into a sidecar's import block, each part only where it is not the default.</summary>
    internal void Write(Utf8JsonWriter writer)
    {
        if (LoadType != Default.LoadType)
        {
            writer.WriteString("loadType", LoadType.ToString());
        }

        AudioEncoding none = AudioEncoding.Default;
        if (Encoding.Compression != none.Compression)
        {
            writer.WriteString("compression", Encoding.Compression.ToString());
        }

        if (Encoding.Quality != none.Quality)
        {
            writer.WriteNumber("quality", Encoding.Quality);
        }

        if (Encoding.SampleRate != none.SampleRate)
        {
            writer.WriteNumber("sampleRate", Encoding.SampleRate);
        }

        if (Encoding.ForceToMono)
        {
            writer.WriteBoolean("forceToMono", true);
        }
    }

    /// <summary>
    /// What a sidecar's import block says of a clip; the default for each part it says nothing of,
    /// and for each that cannot be read, said in the notes.
    /// </summary>
    internal static AudioImport Read(JsonElement root, string relative, List<string> notes)
    {
        if (!root.TryGetProperty("import", out JsonElement import) || import.ValueKind != JsonValueKind.Object)
        {
            return Default;
        }

        AudioEncoding none = AudioEncoding.Default;
        AudioLoadType loadType = Choice(import, "loadType", Default.LoadType, relative, notes, "DecompressOnLoad, CompressedInMemory or Streaming");
        AudioCompression compression = Choice(import, "compression", none.Compression, relative, notes, "AsEncoded, Vorbis, Adpcm or Pcm");
        int quality = Number(import, "quality", none.Quality, AudioEncoding.LeastQuality, AudioEncoding.MostQuality, relative, notes, "a quality");
        int sampleRate = Number(import, "sampleRate", none.SampleRate, 1, AudioEncoding.MostSampleRate, relative, notes, "a sample rate");
        bool mono = import.TryGetProperty("forceToMono", out JsonElement forced) && forced.ValueKind == JsonValueKind.True;

        return new AudioImport(loadType, new AudioEncoding(compression, quality, sampleRate, mono));
    }

    /// <summary>An enum the block names by its value's name, or <paramref name="fallback"/> where it names none.</summary>
    private static T Choice<T>(JsonElement import, string key, T fallback, string relative, List<string> notes, string expected)
        where T : struct, Enum
    {
        if (!import.TryGetProperty(key, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.String
            && Enum.TryParse(value.GetString(), ignoreCase: false, out T read)
            && Enum.IsDefined(read)
            && !int.TryParse(value.GetString(), out _))
        {
            return read;
        }

        notes.Add($"'{relative}' asks for a {Words(key)} of {value.GetRawText()}, which is not {expected}");
        return fallback;
    }

    /// <summary>A whole number from <paramref name="least"/> to <paramref name="most"/>, or <paramref name="fallback"/> where the block says none.</summary>
    private static int Number(JsonElement import, string key, int fallback, int least, int most, string relative, List<string> notes, string what)
    {
        if (!import.TryGetProperty(key, out JsonElement value))
        {
            return fallback;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int read) && read >= least && read <= most)
        {
            return read;
        }

        notes.Add($"'{relative}' asks for {what} of {value.GetRawText()}, which is not a whole number from {least} to {most}");
        return fallback;
    }

    /// <summary>A key as words: <c>loadType</c> as "load type".</summary>
    private static string Words(string key) =>
        string.Concat(key.Select(letter => char.IsUpper(letter) ? $" {char.ToLowerInvariant(letter)}" : letter.ToString()));
}

/// <summary>
/// How a sound clip is encoded as the editor imports it: its Compression Format, Vorbis's
/// Quality, a lower Sample Rate and Force To Mono. As Encoded, a clip is not imported, and is
/// played and packed as its file encodes it.
/// </summary>
/// <param name="Compression">How it is encoded.</param>
/// <param name="Quality">Vorbis's quality, from 1 to 100; read for Vorbis alone.</param>
/// <param name="SampleRate">The sample rate it is lowered to, in hertz; zero keeps its own, as does one no lower than it.</param>
/// <param name="ForceToMono">Whether it is mixed to one channel.</param>
public readonly record struct AudioEncoding(AudioCompression Compression, int Quality, int SampleRate, bool ForceToMono)
{
    /// <summary>The lowest quality.</summary>
    public const int LeastQuality = 1;

    /// <summary>The highest quality.</summary>
    public const int MostQuality = 100;

    /// <summary>What a clip's quality is until it is set.</summary>
    public const int DefaultQuality = 70;

    /// <summary>The highest sample rate a clip can be said to be lowered to.</summary>
    public const int MostSampleRate = 384_000;

    /// <summary>A clip nobody configured: as its file encodes it, its own sample rate and channels.</summary>
    public static AudioEncoding Default { get; } = new(AudioCompression.AsEncoded, DefaultQuality, 0, false);

    /// <summary>Whether it is imported: a format other than As Encoded.</summary>
    public bool Imports => Compression != AudioCompression.AsEncoded;

    /// <summary>
    /// Whether it asks for what only an import makes - mono, a lower sample rate - and is As
    /// Encoded, so it makes none of it.
    /// </summary>
    public bool AsksInVain => !Imports && (ForceToMono || SampleRate != 0);

    /// <summary>It as far as it changes what an import makes: its quality only for Vorbis.</summary>
    public AudioEncoding Made() => this with { Quality = Compression == AudioCompression.Vorbis ? Quality : 0 };

    /// <summary>The settings as the engine reads them.</summary>
    internal NativeAudioImportSettings Native() => new()
    {
        Compression = (uint)Compression,
        Quality = (uint)Math.Clamp(Quality, LeastQuality, MostQuality),
        SampleRate = (uint)Math.Max(0, SampleRate),
        ForceToMono = ForceToMono ? 1u : 0u,
    };
}
