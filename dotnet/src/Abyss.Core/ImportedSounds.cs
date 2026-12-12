using System.Buffers.Binary;
using System.Text.Json;

namespace Abyss.Core;

/// <summary>
/// A sound an importer makes (<see cref="ImportContext.AddSound"/>): its samples, or a sound file it
/// read, and how it is kept - as it is, or encoded as a sound file's import settings encode one - and
/// how it is played.
/// </summary>
/// <remarks>
/// <para>
/// Its settings are the importer's: the Inspector shows them and has none of its own, so one an artist
/// should choose belongs in the importer's settings struct (<see cref="ImportSettingsAttribute"/>).
/// </para>
/// </remarks>
/// <code>
/// var jump = new ImportedSound(44100, 1, samples) { Compression = AudioCompression.Vorbis };
/// context.AddSound("Jump", jump);
/// context.AddSound("Music", ImportedSound.Read(context.Beside("music.ogg")));
/// </code>
public sealed class ImportedSound
{
    /// <summary>The most channels a sound has: two, as the engine plays them.</summary>
    public const int MostChannels = 2;

    private int _quality = AudioEncoding.DefaultQuality;

    /// <summary>A sound of <paramref name="samples"/>, <paramref name="channels"/> of them a frame, <paramref name="sampleRate"/> frames a second.</summary>
    /// <param name="sampleRate">How many frames a second, in hertz: 44100.</param>
    /// <param name="channels">How many channels: 1, or 2 for left and right.</param>
    /// <param name="samples">Its samples from -1 to 1, a frame's channels side by side: left, right, left...</param>
    /// <exception cref="ArgumentException">No samples, a rate or a count of channels it cannot be, or samples that are not whole frames.</exception>
    public ImportedSound(int sampleRate, int channels, float[] samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (sampleRate <= 0 || sampleRate > AudioEncoding.MostSampleRate)
        {
            throw new ArgumentException($"a sound is from 1 to {AudioEncoding.MostSampleRate} frames a second, not {sampleRate}", nameof(sampleRate));
        }

        if (channels is < 1 or > MostChannels)
        {
            throw new ArgumentException($"a sound has 1 or {MostChannels} channels, not {channels}", nameof(channels));
        }

        if (samples.Length == 0 || samples.Length % channels != 0)
        {
            throw new ArgumentException($"{samples.Length} samples are not whole frames of {channels} channels", nameof(samples));
        }

        SampleRate = sampleRate;
        Channels = channels;
        Samples = samples;
    }

    private ImportedSound(string file) => File = file;

    /// <summary>
    /// The sound in the file at <paramref name="fullPath"/>, one the engine plays: a WAV, an Ogg Vorbis,
    /// an MP3 or a FLAC. Read as the import ends, so it is read beside the file with
    /// <see cref="ImportContext.Beside"/> to be imported again when it changes.
    /// </summary>
    /// <exception cref="ArgumentException">It is no sound file the engine plays.</exception>
    /// <exception cref="FileNotFoundException">It is not there.</exception>
    public static ImportedSound Read(string fullPath)
    {
        ArgumentException.ThrowIfNullOrEmpty(fullPath);
        if (!AudioImport.IsAudio(fullPath))
        {
            throw new ArgumentException($"{System.IO.Path.GetFileName(fullPath)} is no sound the engine plays: {string.Join(", ", AudioImport.Extensions)}", nameof(fullPath));
        }

        return System.IO.File.Exists(fullPath) ? new ImportedSound(fullPath) : throw new FileNotFoundException("The sound is not there.", fullPath);
    }

    /// <summary>How many frames a second; zero for a sound read from a file.</summary>
    public int SampleRate { get; }

    /// <summary>How many channels; zero for a sound read from a file.</summary>
    public int Channels { get; }

    /// <summary>Its samples, as <see cref="ImportedSound(int, int, float[])"/> takes them; empty for a sound read from a file.</summary>
    public float[] Samples { get; } = [];

    /// <summary>How it is kept once loaded: decoded whole, kept encoded, or streamed.</summary>
    public AudioLoadType LoadType { get; set; }

    /// <summary>How it is encoded as it is imported; As Encoded keeps a file as it is, and samples as 16-bit PCM.</summary>
    public AudioCompression Compression { get; set; }

    /// <summary>Vorbis's quality, from 1 to 100; read for Vorbis alone.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Set to less than 1 or more than 100.</exception>
    public int Quality
    {
        get => _quality;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, AudioEncoding.LeastQuality);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, AudioEncoding.MostQuality);
            _quality = value;
        }
    }

    /// <summary>The file it was read from, its whole path; null for one of samples.</summary>
    internal string? File { get; }

    /// <summary>How it is encoded, as a sound file's import settings say it.</summary>
    internal AudioEncoding Encoding => AudioEncoding.Default with { Compression = Compression, Quality = Quality };

    /// <summary>
    /// Writes it to <paramref name="artifact"/> as it is kept: its file as it is, or its samples as a
    /// 16-bit PCM WAV, or either encoded as <see cref="Compression"/> says.
    /// </summary>
    /// <param name="artifact">Where it is written, its whole path.</param>
    internal void Write(string artifact)
    {
        string? folder = System.IO.Path.GetDirectoryName(artifact);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        string source = File ?? artifact + ".wav";
        if (File is null)
        {
            System.IO.File.WriteAllBytes(Compression == AudioCompression.AsEncoded ? artifact : source, Wav());
        }

        if (Compression == AudioCompression.AsEncoded)
        {
            if (File is not null)
            {
                System.IO.File.Copy(File, artifact, overwrite: true);
            }

            return;
        }

        try
        {
            AudioImporter.Import(source, Encoding, artifact);
        }
        finally
        {
            if (File is null)
            {
                System.IO.File.Delete(source);
            }
        }
    }

    /// <summary>Its samples as a 16-bit PCM WAV's bytes.</summary>
    internal byte[] Wav()
    {
        int data = Samples.Length * 2;
        byte[] bytes = new byte[44 + data];
        Span<byte> at = bytes;
        "RIFF"u8.CopyTo(at);
        BinaryPrimitives.WriteInt32LittleEndian(at[4..], 36 + data);
        "WAVEfmt "u8.CopyTo(at[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(at[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(at[20..], 1);
        BinaryPrimitives.WriteInt16LittleEndian(at[22..], (short)Channels);
        BinaryPrimitives.WriteInt32LittleEndian(at[24..], SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(at[28..], SampleRate * Channels * 2);
        BinaryPrimitives.WriteInt16LittleEndian(at[32..], (short)(Channels * 2));
        BinaryPrimitives.WriteInt16LittleEndian(at[34..], 16);
        "data"u8.CopyTo(at[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(at[40..], data);
        for (int i = 0; i < Samples.Length; i++)
        {
            float sample = float.IsNaN(Samples[i]) ? 0f : Math.Clamp(Samples[i], -1f, 1f);
            BinaryPrimitives.WriteInt16LittleEndian(at[(44 + (i * 2))..], (short)MathF.Round(sample * short.MaxValue));
        }

        return bytes;
    }
}

/// <summary>
/// What the editor keeps of a sound an importer made, beside it in the cache: how long it is, its rate
/// and channels, and how it is kept and played - what the world is told, the Inspector shows and a
/// build packs it with.
/// </summary>
/// <param name="Frames">How many frames it holds: a sample of each channel.</param>
/// <param name="SampleRate">How many frames a second, in hertz.</param>
/// <param name="Channels">How many channels.</param>
/// <param name="LoadType">How it is kept once loaded.</param>
/// <param name="Compression">How it was encoded as it was imported.</param>
public sealed record ImportedSoundInfo(ulong Frames, uint SampleRate, uint Channels, AudioLoadType LoadType, AudioCompression Compression)
{
    /// <summary>How long it plays.</summary>
    public TimeSpan Length => SampleRate == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)Frames / SampleRate);

    /// <summary>What the engine plays it with.</summary>
    public AudioSettings Settings => new() { LoadType = LoadType };

    /// <summary>It as JSON, as <see cref="Read"/> reads it.</summary>
    public string ToJson() => JsonFiles.Text(writer =>
    {
        writer.WriteStartObject();
        writer.WriteNumber("frames", Frames);
        writer.WriteNumber("sampleRate", SampleRate);
        writer.WriteNumber("channels", Channels);
        writer.WriteString("loadType", LoadType.ToString());
        writer.WriteString("compression", Compression.ToString());
        writer.WriteEndObject();
    });

    /// <summary>What <see cref="ToJson"/> wrote, or null where <paramref name="json"/> is not that.</summary>
    public static ImportedSoundInfo? Read(string json)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(json);
            JsonElement root = read.RootElement;
            return new ImportedSoundInfo(
                root.GetProperty("frames").GetUInt64(),
                root.GetProperty("sampleRate").GetUInt32(),
                root.GetProperty("channels").GetUInt32(),
                Enum.Parse<AudioLoadType>(root.GetProperty("loadType").GetString()!),
                Enum.Parse<AudioCompression>(root.GetProperty("compression").GetString()!));
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or FormatException)
        {
            return null;
        }
    }
}
