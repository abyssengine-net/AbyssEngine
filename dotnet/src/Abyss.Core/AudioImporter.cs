using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How a sound clip is encoded as it is imported: what its import settings call its Compression Format.</summary>
public enum AudioCompression : uint
{
    /// <summary>As its file encodes it: not imported, played and packed as the file is.</summary>
    AsEncoded = 0,

    /// <summary>Ogg Vorbis, at a quality: the smallest, decoded as it plays.</summary>
    Vorbis = 1,

    /// <summary>IMA ADPCM, four bits a sample: a quarter of PCM, and cheap to decode.</summary>
    Adpcm = 2,

    /// <summary>16-bit PCM: the largest, and nothing to decode.</summary>
    Pcm = 3,
}

/// <summary>What an import of a sound clip made: how long it is, how much of it there is, and what it was made from.</summary>
/// <remarks>Laid out to match the engine's own <c>ImportedAudio</c>, thirty-two bytes.</remarks>
/// <param name="Bytes">How long the import is, in bytes.</param>
/// <param name="Frames">How many frames it holds: a sample of each channel.</param>
/// <param name="SampleRate">Its sample rate, in hertz.</param>
/// <param name="Channels">How many channels it has.</param>
/// <param name="SourceRate">The source's sample rate, in hertz.</param>
/// <param name="SourceChannels">How many channels the source has.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ImportedAudio(
    ulong Bytes,
    ulong Frames,
    uint SampleRate,
    uint Channels,
    uint SourceRate,
    uint SourceChannels);

/// <summary>What a clip's file is encoded as, as the inspector names it.</summary>
public enum AudioCodec : uint
{
    /// <summary>Something else the engine reads.</summary>
    Other = 0,

    /// <summary>PCM, of any width.</summary>
    Pcm = 1,

    /// <summary>ADPCM.</summary>
    Adpcm = 2,

    /// <summary>Vorbis.</summary>
    Vorbis = 3,

    /// <summary>MP3.</summary>
    Mp3 = 4,

    /// <summary>FLAC.</summary>
    Flac = 5,
}

/// <summary>What a clip's file holds: how many frames, at what rate, of how many channels, encoded how.</summary>
/// <remarks>Laid out to match the engine's own <c>AudioShape</c>, twenty-four bytes.</remarks>
/// <param name="Frames">How many frames it holds.</param>
/// <param name="SampleRate">Its sample rate, in hertz.</param>
/// <param name="Channels">How many channels it has: one or two.</param>
/// <param name="Codec">What it is encoded as.</param>
/// <param name="Reserved">Nothing; zero.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct AudioShape(ulong Frames, uint SampleRate, uint Channels, AudioCodec Codec, uint Reserved)
{
    /// <summary>How long it plays, at its own pitch.</summary>
    public TimeSpan Length => SampleRate == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)Frames / SampleRate);
}

/// <summary>
/// A clip's waveform: what its file holds, and for each channel each column's lowest and highest
/// sample, from -1 to 1.
/// </summary>
/// <param name="Shape">What its file holds.</param>
/// <param name="Columns">How many columns wide it is.</param>
/// <param name="Values">Each channel in turn, two floats a column: its lowest, then its highest.</param>
public sealed record AudioPeaks(AudioShape Shape, int Columns, float[] Values)
{
    /// <summary>The lowest and highest sample of a channel's column.</summary>
    public (float Low, float High) At(int channel, int column)
    {
        int at = ((channel * Columns) + column) * 2;
        return (Values[at], Values[at + 1]);
    }
}

/// <summary>An <see cref="AudioEncoding"/> as the engine reads it, sixteen bytes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NativeAudioImportSettings
{
    public uint Compression;
    public uint Quality;
    public uint SampleRate;
    public uint ForceToMono;
}

/// <summary>
/// The engine's importer of sound clips: a clip's file read whole, mixed to mono and its sample
/// rate lowered if asked, and written again as Ogg Vorbis, IMA ADPCM or 16-bit PCM; see
/// <c>abyss_core::audio::import</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Into the project's cache</b>, beside its textures and models: <c>cache/audio/2c/2c41....ogg</c>,
/// or <c>.wav</c>, named by the clip's identity, so a clip renamed or moved keeps its import. The
/// editor imports in the background and tells the world (<see cref="World.UseImportedAudio"/>),
/// and a game played from its folders reads the imports it made (<see cref="UseCache"/>).
/// </para>
/// <para>
/// A clip As Encoded is not imported: it is played and packed as its file is.
/// </para>
/// </remarks>
public static unsafe class AudioImporter
{
    private static uint? _version;

    /// <summary>The importer's version: an import made by another is made again.</summary>
    public static uint Version
    {
        get
        {
            if (_version is { } known)
            {
                return known;
            }

            uint version;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_audio_importer_version(&version), nameof(AbyssFfi.abyss_audio_importer_version));
            _version = version;
            return version;
        }
    }

    /// <summary>Where a clip's import is kept in a cache: <c>audio/b6/&lt;id&gt;.ogg</c> for Vorbis, <c>.wav</c> for ADPCM and PCM.</summary>
    /// <param name="cache">The cache folder, its whole path.</param>
    /// <param name="id">The clip's identity.</param>
    /// <param name="compression">How it is encoded, which its extension says.</param>
    public static string ArtifactOf(string cache, AssetGuid id, AudioCompression compression)
    {
        ArgumentNullException.ThrowIfNull(cache);

        string hex = id.ToString();
        return Path.Combine(cache, "audio", hex[..2], hex + (compression == AudioCompression.Vorbis ? ".ogg" : ".wav"));
    }

    /// <summary>Imports <paramref name="source"/> as <paramref name="encoding"/> says, into <paramref name="artifact"/>. Any thread.</summary>
    /// <param name="source">The sound file, its whole path.</param>
    /// <param name="encoding">How it is encoded; As Encoded is refused, being no import.</param>
    /// <param name="artifact">The file to write, its whole path; written whole, its folder made.</param>
    /// <returns>What it made.</returns>
    /// <exception cref="AbyssException">The source cannot be read or is no sound the engine plays, or the import cannot be written; the message says which and why.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static ImportedAudio Import(string source, AudioEncoding encoding, string artifact)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        NativeAudioImportSettings settings = encoding.Native();
        ImportedAudio made;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_audio_import(source, &settings, artifact, &made),
            nameof(AbyssFfi.abyss_audio_import));
        return made;
    }

    /// <summary>
    /// Reads a clip's file whole: what it holds, and its waveform <paramref name="columns"/> wide.
    /// No world; any thread, and it takes as long as the file takes to decode.
    /// </summary>
    /// <param name="file">The sound file, its whole path: a clip's own, or its import.</param>
    /// <param name="columns">How many columns wide the waveform is.</param>
    /// <exception cref="AbyssException">The file cannot be read, or is no sound the engine plays.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    public static AudioPeaks Peaks(string file, int columns)
    {
        ArgumentException.ThrowIfNullOrEmpty(file);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);

        // Two channels' worth, which is the most a clip has.
        var values = new float[columns * 4];
        AudioShape shape;
        fixed (float* into = values)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_peaks(file, (uint)columns, into, (uint)values.Length, &shape),
                nameof(AbyssFfi.abyss_audio_peaks));
        }

        return new AudioPeaks(shape, columns, values[..(int)(shape.Channels * columns * 2)]);
    }

    /// <summary>
    /// Tells <paramref name="world"/> of every clip under <paramref name="database"/>'s root that is
    /// imported and that <paramref name="cache"/> holds the import of: what a game played from its
    /// folders plays them from, the imports the editor made.
    /// </summary>
    /// <param name="world">The world to tell.</param>
    /// <param name="database">What every file under the asset root is called, and its settings.</param>
    /// <param name="cache">The cache the imports are in, its whole path.</param>
    /// <returns>What could not be used, in words: each clip with no import there, which is played as its file encodes it.</returns>
    public static IReadOnlyList<string> UseCache(World world, AssetDatabase database, string cache)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(cache);

        var problems = new List<string>();
        foreach ((string path, AssetGuid id) in database.Files)
        {
            AudioEncoding encoding = database.AudioOf(path).Encoding;
            if (!AudioImport.IsAudio(path) || !id.Known || !encoding.Imports)
            {
                continue;
            }

            string artifact = ArtifactOf(cache, id, encoding.Compression);
            if (!File.Exists(artifact))
            {
                problems.Add($"{path} has not been imported, so it is played as its file encodes it: open the project in the editor to import it");
                continue;
            }

            try
            {
                world.UseImportedAudio(path, artifact);
            }
            catch (AbyssException refused)
            {
                problems.Add($"{path}'s import could not be used, so it is played as its file encodes it: {refused.Message}");
            }
        }

        return problems;
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Says the project's clip at <paramref name="path"/> is read from its import at
    /// <paramref name="artifact"/>, in place of its file, or from its file again for null: every
    /// load of the path reads it, and a clip loaded already is read again from it, under the id it
    /// has. A sound of it playing on goes on as it began.
    /// </summary>
    /// <param name="path">The clip, by its path under the asset root.</param>
    /// <param name="artifact">The import, its whole path; null to read the clip's file again.</param>
    /// <exception cref="AbyssException">The path leaves the asset root.</exception>
    public void UseImportedAudio(string path, string? artifact)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_audio_use_imported(_handle, path, artifact),
                nameof(AbyssFfi.abyss_audio_use_imported));
        }
    }
}
