using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// What the cache holds of one texture: the source it was imported from, as it was then, the
/// settings that made its pixels, the importer that made them, and what it made.
/// </summary>
/// <param name="Source">The source, by its path under the asset root.</param>
/// <param name="Length">The source's length then, in bytes.</param>
/// <param name="Written">When the source was last written then.</param>
/// <param name="Hash">The source's SHA-256 then, in hexadecimal.</param>
/// <param name="Pixels">The settings that made its pixels; see <see cref="ImportSettings.PixelSettings(ImportTarget)"/>.</param>
/// <param name="Importer">The importer's version; see <see cref="TextureImporter.Version"/>.</param>
/// <param name="Made">What the import made.</param>
/// <param name="Target">What it was imported for: a desktop's GPUs, as every texture the editor draws is, or a phone's, in a platform's cache.</param>
public sealed record CachedTexture(
    string Source,
    long Length,
    DateTime Written,
    string Hash,
    ImportSettings Pixels,
    uint Importer,
    ImportedTexture Made,
    ImportTarget Target = default);

/// <summary>
/// The project's <c>cache</c> folder, beside its <c>assets</c>, <c>scripts</c> and <c>shaders</c>:
/// each texture as the GPU takes it, made from its source by the engine's importer, and a record
/// of what each was made from.
/// </summary>
/// <remarks>
/// <para>
/// <b>The editor's, and nobody else's.</b> The Project panel does not show it, and nothing in it is
/// a source: delete it, and every texture is imported again. A <c>.gitignore</c> inside it holding
/// <c>*</c> keeps it out of version control without touching the game's own.
/// </para>
/// <para>
/// <b>One file a texture, by its identity</b>, <c>textures/2c/2c41....ktx2</c>, so a texture renamed
/// or moved keeps its import; and <c>imports.json</c> beside them, saying what each was made from.
/// A texture is <b>current</b> when its import was made by this importer, with the settings it
/// has, from the source as it is - told by its length and when it was written, and by its hash
/// when those differ, so a file touched and not changed is not imported again.
/// </para>
/// <para>
/// <b>And a platform's</b>, in a folder of its own inside it - <c>cache/android</c>, each texture
/// as a game built for Android ships it - laid out as the editor's is; see <see cref="PlatformTextures"/>.
/// </para>
/// <para>Interface thread; a platform's, the thread that builds for it.</para>
/// </remarks>
public sealed class TextureCache
{
    /// <summary>The cache folder's name, beside the asset root.</summary>
    public const string FolderName = "cache";

    /// <summary>The record of what each texture was made from, in the cache folder.</summary>
    public const string ManifestName = "imports.json";

    private const int ManifestVersion = 1;

    private readonly Dictionary<AssetGuid, CachedTexture> _entries = [];

    /// <summary>The cache folder, its whole path; empty with no project, when nothing is cached.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>What went wrong opening or writing it, which is never fatal: a texture not cached is drawn from its source.</summary>
    public string? Problem { get; private set; }

    /// <summary>How many textures it holds.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// Opens the cache folder in a project's folder, making it and its <c>.gitignore</c> if they
    /// are not there, and reads what it holds.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which caches nothing.</param>
    /// <param name="platform">The folder in it of a platform's imports, <c>android</c>; null for the editor's own.</param>
    /// <returns>Whether there is a cache to use.</returns>
    public bool Open(string home, string? platform = null)
    {
        ArgumentNullException.ThrowIfNull(home);

        _entries.Clear();
        Problem = null;
        Root = string.Empty;

        if (MakeFolder(home, out string? problem) is not { } root)
        {
            Problem = problem;
            return false;
        }

        if (platform is not null)
        {
            root = Path.Combine(root, platform);
            try
            {
                Directory.CreateDirectory(root);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Problem = $"the cache folder {platform} could not be made: {error.Message}";
                return false;
            }
        }

        Root = root;
        Read();
        return true;
    }

    /// <summary>
    /// Makes the cache folder in a project's folder, and its <c>.gitignore</c>, where they are not
    /// there: what each kind of import kept in it opens first.
    /// </summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none.</param>
    /// <param name="problem">Why it could not be made, or null.</param>
    /// <returns>The folder, its whole path; null for no project, or where it could not be made.</returns>
    public static string? MakeFolder(string home, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(home);

        problem = null;
        if (home.Length == 0)
        {
            return null;
        }

        string root = Path.Combine(home, FolderName);
        try
        {
            Directory.CreateDirectory(root);
            string ignore = Path.Combine(root, ".gitignore");
            if (!File.Exists(ignore))
            {
                File.WriteAllText(ignore, "# The editor's, made again whenever it is deleted.\n*\n");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            problem = $"the cache folder could not be made: {error.Message}";
            return null;
        }

        return root;
    }

    /// <summary>Where a texture's import is, its whole path, whether or not it is there yet.</summary>
    /// <param name="id">The texture's identity.</param>
    public string ArtifactOf(AssetGuid id)
    {
        string hex = id.ToString();
        return Path.Combine(Root, "textures", hex[..2], hex + ".ktx2");
    }

    /// <summary>What the cache holds of a texture, current or not; null for nothing.</summary>
    public CachedTexture? Of(AssetGuid id) => _entries.GetValueOrDefault(id);

    /// <summary>
    /// What the cache holds of a texture if it is current: made by this importer, with these
    /// settings, for this target, from the source as its length and the time it was written say it
    /// is now, and the import still there. Null when it is not, or when only its hash could say.
    /// </summary>
    /// <param name="id">The texture's identity.</param>
    /// <param name="source">The source, its whole path.</param>
    /// <param name="settings">The settings it has now.</param>
    /// <param name="target">What it is imported for: a desktop's, as the editor's own imports are, where nothing is said.</param>
    public CachedTexture? Current(AssetGuid id, string source, ImportSettings settings, ImportTarget target = default)
    {
        if (Root.Length == 0 || _entries.GetValueOrDefault(id) is not { } held)
        {
            return null;
        }

        if (!Made(held, settings, target) || !Whole(id, settings))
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

    /// <summary>Whether a hash and settings are what the cache already holds for a texture: a source touched and not changed.</summary>
    public bool Holds(AssetGuid id, string hash, ImportSettings settings, ImportTarget target = default) =>
        _entries.GetValueOrDefault(id) is { } held
        && held.Hash == hash
        && Made(held, settings, target)
        && Whole(id, settings);

    private bool Whole(AssetGuid id, ImportSettings settings) => IsWhole(ArtifactOf(id), settings);

    /// <summary>
    /// Whether a texture's import at <paramref name="artifact"/> is all there: a cubemap's light beside
    /// it as well, which an import made before the importer wrote it lacks, and which a sky then
    /// lights nothing without.
    /// </summary>
    internal static bool IsWhole(string artifact, ImportSettings settings) =>
        File.Exists(artifact)
        && (settings.TextureType != ImportTextureType.Cubemap || TextureImporter.LightMapsOf(artifact).All(File.Exists));

    /// <summary>Whether what the cache holds was made by this importer with these settings for this target.</summary>
    private static bool Made(CachedTexture held, ImportSettings settings, ImportTarget target) =>
        held.Importer == TextureImporter.Version && held.Target == target && held.Pixels == settings.PixelSettings(target);

    /// <summary>Writes down what a texture's import was made from, and saves the record.</summary>
    public void Record(AssetGuid id, CachedTexture entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (Root.Length == 0)
        {
            return;
        }

        _entries[id] = entry;
        Write();
    }

    /// <summary>The SHA-256 of a file, in hexadecimal. Any thread.</summary>
    public static string HashOf(string file)
    {
        // Shared with whatever writes it meanwhile - a noise texture's settings saved as they are
        // changed, a picture saved from a paint program - which a hash read alone would refuse: the
        // file written is imported again, and this import's result is let go of.
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(stream));
    }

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
                || !root.TryGetProperty("textures", out JsonElement textures))
            {
                // Another build's record: everything is imported again, which is what a cache is for.
                return;
            }

            foreach (JsonProperty texture in textures.EnumerateObject())
            {
                if (Entry(texture.Value) is { } entry && AssetGuid.Parse(texture.Name) is { Known: true } id)
                {
                    _entries[id] = entry;
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            // A record that cannot be read is no record: every texture is imported again.
            _entries.Clear();
            Problem = $"{ManifestName} could not be read, so every texture is imported again: {error.Message}";
        }
    }

    private static CachedTexture? Entry(JsonElement held)
    {
        JsonElement made = held.GetProperty("made");
        uint[] pixels = [.. held.GetProperty("pixels").EnumerateArray().Select(number => number.GetUInt32())];
        if (pixels.Length != 13)
        {
            return null;
        }

        return new CachedTexture(
            held.GetProperty("source").GetString() ?? string.Empty,
            held.GetProperty("length").GetInt64(),
            new DateTime(held.GetProperty("written").GetInt64(), DateTimeKind.Utc),
            held.GetProperty("hash").GetString() ?? string.Empty,
            new ImportSettings(
                (ImportAxes)pixels[0],
                (ImportColor)pixels[1],
                (ImportFilter)pixels[2],
                (ImportWrap)pixels[3],
                (ImportMipmaps)pixels[4],
                (ImportMipFilter)pixels[5],
                pixels[6],
                pixels[7],
                (ImportTextureType)pixels[8],
                (ImportCompression)pixels[9],
                Shape: (ImportShape)pixels[10],
                Columns: pixels[11],
                Rows: pixels[12]),
            held.GetProperty("importer").GetUInt32(),
            new ImportedTexture(
                made.GetProperty("width").GetUInt32(),
                made.GetProperty("height").GetUInt32(),
                made.GetProperty("levels").GetUInt32(),
                (ImportedFormat)made.GetProperty("format").GetUInt32(),
                made.GetProperty("bytes").GetUInt64(),
                made.GetProperty("sourceWidth").GetUInt32(),
                made.GetProperty("sourceHeight").GetUInt32(),
                made.GetProperty("depth").GetUInt32()),
            held.TryGetProperty("target", out JsonElement target)
                ? new ImportTarget((ImportGpu)target.GetProperty("gpu").GetUInt32(), (ImportFormat)target.GetProperty("format").GetUInt32())
                : ImportTarget.Desktop);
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
                writer.WriteStartObject("textures");

                foreach ((AssetGuid id, CachedTexture entry) in _entries.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal))
                {
                    writer.WriteStartObject(id.ToString());
                    writer.WriteString("source", entry.Source);
                    writer.WriteNumber("length", entry.Length);
                    writer.WriteNumber("written", entry.Written.Ticks);
                    writer.WriteString("hash", entry.Hash);
                    writer.WriteStartArray("pixels");
                    ImportSettings pixels = entry.Pixels;
                    foreach (uint number in (ReadOnlySpan<uint>)[(uint)pixels.Axes, (uint)pixels.Color, (uint)pixels.Filter, (uint)pixels.Wrap, (uint)pixels.Mipmaps, (uint)pixels.MipFilter, pixels.MaxSize, pixels.Aniso, (uint)pixels.TextureType, (uint)pixels.Compression, (uint)pixels.Shape, pixels.Columns, pixels.Rows])
                    {
                        writer.WriteNumberValue(number);
                    }

                    writer.WriteEndArray();
                    writer.WriteNumber("importer", entry.Importer);
                    writer.WriteStartObject("made");
                    writer.WriteNumber("width", entry.Made.Width);
                    writer.WriteNumber("height", entry.Made.Height);
                    writer.WriteNumber("levels", entry.Made.Levels);
                    writer.WriteNumber("format", (uint)entry.Made.Format);
                    writer.WriteNumber("bytes", entry.Made.Bytes);
                    writer.WriteNumber("sourceWidth", entry.Made.SourceWidth);
                    writer.WriteNumber("sourceHeight", entry.Made.SourceHeight);
                    writer.WriteNumber("depth", entry.Made.Depth);
                    writer.WriteEndObject();

                    // A desktop's, as every one the editor imports is, says none.
                    if (!entry.Target.IsDesktop)
                    {
                        writer.WriteStartObject("target");
                        writer.WriteNumber("gpu", (uint)entry.Target.Gpu);
                        writer.WriteNumber("format", (uint)entry.Target.Format);
                        writer.WriteEndObject();
                    }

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
