using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the cache holds of one sound clip: the source it was imported from, as it was then, how it
/// was encoded, the importer that made it, and what it made.
/// </summary>
/// <param name="Source">The source, by its path under the asset root.</param>
/// <param name="Length">The source's length then, in bytes.</param>
/// <param name="Written">When the source was last written then.</param>
/// <param name="Hash">The source's SHA-256 then, in hexadecimal.</param>
/// <param name="Encoding">How it was encoded; see <see cref="AudioEncoding.Made"/>.</param>
/// <param name="Importer">The importer's version; see <see cref="AudioImporter.Version"/>.</param>
/// <param name="Made">What the import made.</param>
public sealed record CachedAudio(
    string Source,
    long Length,
    DateTime Written,
    string Hash,
    AudioEncoding Encoding,
    uint Importer,
    ImportedAudio Made);

/// <summary>
/// The sound clips of the project's <c>cache</c> folder: each clip imported as Vorbis, ADPCM or
/// PCM, made from its source by the engine's importer, and a record of what each was made from.
/// </summary>
/// <remarks>
/// <para>
/// <b>Beside the textures</b> in the folder <see cref="TextureCache"/> makes, and as they are kept:
/// one file a clip, by its identity, <c>audio/2c/2c41....ogg</c>, and <c>audio.json</c> saying what
/// each was made from. A clip is <b>current</b> when its import was made by this importer, encoded
/// as it is now, from the source as it is - told by its length and when it was written, and by its
/// hash when those differ.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class AudioCache
{
    /// <summary>The record of what each clip was made from, in the cache folder.</summary>
    public const string ManifestName = "audio.json";

    private const int ManifestVersion = 1;

    private readonly Dictionary<AssetGuid, CachedAudio> _entries = [];

    /// <summary>The cache folder, its whole path; empty with no project, when nothing is cached.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>What went wrong reading or writing its record, which is never fatal: a clip not cached is played as its file encodes it.</summary>
    public string? Problem { get; private set; }

    /// <summary>
    /// Opens the cache folder in a project's folder, making it if it is not there, and reads what it
    /// holds of the project's clips.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which caches nothing.</param>
    /// <returns>Whether there is a cache to use.</returns>
    public bool Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        _entries.Clear();
        Root = TextureCache.MakeFolder(home, out string? problem) ?? string.Empty;
        Problem = problem;
        if (Root.Length == 0)
        {
            return false;
        }

        Read();
        return true;
    }

    /// <summary>Where a clip's import is, its whole path, whether or not it is there yet.</summary>
    /// <param name="id">The clip's identity.</param>
    /// <param name="compression">How it is encoded, which its extension says.</param>
    public string ArtifactOf(AssetGuid id, AudioCompression compression) => AudioImporter.ArtifactOf(Root, id, compression);

    /// <summary>What the cache holds of a clip, current or not; null for nothing.</summary>
    public CachedAudio? Of(AssetGuid id) => _entries.GetValueOrDefault(id);

    /// <summary>
    /// What the cache holds of a clip if it is current: made by this importer, encoded as
    /// <paramref name="encoding"/> says, from the source as its length and the time it was written
    /// say it is now, and the import still there. Null when it is not, or when only its hash could
    /// say.
    /// </summary>
    public CachedAudio? Current(AssetGuid id, string source, AudioEncoding encoding)
    {
        if (Root.Length == 0 || _entries.GetValueOrDefault(id) is not { } held || !Made(held, id, encoding))
        {
            return null;
        }

        try
        {
            var file = new FileInfo(source);
            return file.Exists && file.Length == held.Length && file.LastWriteTimeUtc == held.Written ? held : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Whether a hash and an encoding are what the cache already holds for a clip: a source touched and not changed.</summary>
    public bool Holds(AssetGuid id, string hash, AudioEncoding encoding) =>
        _entries.GetValueOrDefault(id) is { } held && held.Hash == hash && Made(held, id, encoding);

    /// <summary>Writes down what a clip's import was made from, and saves the record.</summary>
    public void Record(AssetGuid id, CachedAudio entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (Root.Length == 0)
        {
            return;
        }

        _entries[id] = entry;
        Write();
    }

    /// <summary>Whether what the cache holds was made by this importer, encoded so, and is there.</summary>
    private bool Made(CachedAudio held, AssetGuid id, AudioEncoding encoding) =>
        held.Importer == AudioImporter.Version
        && held.Encoding == encoding.Made()
        && File.Exists(ArtifactOf(id, encoding.Compression));

    private string Manifest => Path.Combine(Root, ManifestName);

    private void Read()
    {
        if (!File.Exists(Manifest))
        {
            return;
        }

        try
        {
            using JsonDocument read = JsonDocument.Parse(File.ReadAllBytes(Manifest));
            JsonElement root = read.RootElement;

            if (!root.TryGetProperty("version", out JsonElement version) || version.GetInt32() != ManifestVersion
                || !root.TryGetProperty("clips", out JsonElement clips))
            {
                // Another build's record: every clip is imported again, which is what a cache is for.
                return;
            }

            foreach (JsonProperty clip in clips.EnumerateObject())
            {
                if (AssetGuid.Parse(clip.Name) is { Known: true } id)
                {
                    _entries[id] = Entry(clip.Value);
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            // A record that cannot be read is no record: every clip is imported again.
            _entries.Clear();
            Problem = $"{ManifestName} could not be read, so every clip is imported again: {error.Message}";
        }
    }

    private static CachedAudio Entry(JsonElement held)
    {
        JsonElement encoding = held.GetProperty("encoding");
        JsonElement made = held.GetProperty("made");

        return new CachedAudio(
            held.GetProperty("source").GetString() ?? string.Empty,
            held.GetProperty("length").GetInt64(),
            new DateTime(held.GetProperty("written").GetInt64(), DateTimeKind.Utc),
            held.GetProperty("hash").GetString() ?? string.Empty,
            new AudioEncoding(
                (AudioCompression)encoding.GetProperty("compression").GetUInt32(),
                encoding.GetProperty("quality").GetInt32(),
                encoding.GetProperty("sampleRate").GetInt32(),
                encoding.GetProperty("forceToMono").GetBoolean()),
            held.GetProperty("importer").GetUInt32(),
            new ImportedAudio(
                made.GetProperty("bytes").GetUInt64(),
                made.GetProperty("frames").GetUInt64(),
                made.GetProperty("sampleRate").GetUInt32(),
                made.GetProperty("channels").GetUInt32(),
                made.GetProperty("sourceRate").GetUInt32(),
                made.GetProperty("sourceChannels").GetUInt32()));
    }

    private void Write()
    {
        try
        {
            string partial = Manifest + ".partial";
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", ManifestVersion);
                writer.WriteStartObject("clips");

                foreach ((AssetGuid id, CachedAudio entry) in _entries.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal))
                {
                    writer.WriteStartObject(id.ToString());
                    writer.WriteString("source", entry.Source);
                    writer.WriteNumber("length", entry.Length);
                    writer.WriteNumber("written", entry.Written.Ticks);
                    writer.WriteString("hash", entry.Hash);
                    writer.WriteStartObject("encoding");
                    writer.WriteNumber("compression", (uint)entry.Encoding.Compression);
                    writer.WriteNumber("quality", entry.Encoding.Quality);
                    writer.WriteNumber("sampleRate", entry.Encoding.SampleRate);
                    writer.WriteBoolean("forceToMono", entry.Encoding.ForceToMono);
                    writer.WriteEndObject();
                    writer.WriteNumber("importer", entry.Importer);
                    writer.WriteStartObject("made");
                    writer.WriteNumber("bytes", entry.Made.Bytes);
                    writer.WriteNumber("frames", entry.Made.Frames);
                    writer.WriteNumber("sampleRate", entry.Made.SampleRate);
                    writer.WriteNumber("channels", entry.Made.Channels);
                    writer.WriteNumber("sourceRate", entry.Made.SourceRate);
                    writer.WriteNumber("sourceChannels", entry.Made.SourceChannels);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            File.Move(partial, Manifest, overwrite: true);
            Problem = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{ManifestName} could not be written: {error.Message}";
        }
    }
}
