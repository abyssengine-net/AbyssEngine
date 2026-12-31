using System.Text.Json;
using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>A file an import read beside the one it imported, as it was then; a length of -1 for one that was not there.</summary>
/// <param name="Path">Its whole path.</param>
/// <param name="Length">Its length then, in bytes; -1 where it was missing.</param>
/// <param name="Written">When it was last written then.</param>
public sealed record CachedRead(string Path, long Length, DateTime Written);

/// <summary>
/// What the cache holds of one file a package's or the game's importer imported: the source as it was
/// then, the importer and its settings, what it read beside the file, and what it made.
/// </summary>
/// <param name="Source">The source, by its path under the asset root.</param>
/// <param name="Length">The source's length then, in bytes.</param>
/// <param name="Written">When the source was last written then.</param>
/// <param name="Hash">The source's SHA-256 then, in hexadecimal.</param>
/// <param name="Importer">The importer, by its name.</param>
/// <param name="Version">The importer's version.</param>
/// <param name="Settings">What the file's sidecar kept of its settings then; empty for nothing set.</param>
/// <param name="Reads">What it read beside the file.</param>
/// <param name="Outputs">What it made, each by its label and kind, in order.</param>
/// <param name="Warnings">What it said of the file.</param>
public sealed record CachedImport(
    string Source,
    long Length,
    DateTime Written,
    string Hash,
    string Importer,
    int Version,
    string Settings,
    IReadOnlyList<CachedRead> Reads,
    IReadOnlyList<(string Label, ImportedKind Kind)> Outputs,
    IReadOnlyList<string> Warnings);

/// <summary>
/// The imports of the project's <c>cache</c> folder made by packages' and the game's importers of
/// files: each file's under its identity, <c>imports/2c/2c41....Font.ttf</c>, and <c>files.json</c>
/// saying what each was made from.
/// </summary>
/// <remarks>
/// <para>
/// A file is <b>current</b> when its import was made by its importer at its version, with its settings
/// as they are, from the source as it is - its length and when it was written - and from every file it
/// read beside it as it is; and what it made is still there.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class FileImportCache
{
    /// <summary>
    /// The record of what each file was made from, in the cache folder: its own, as each cache's is,
    /// since a cache writes its record whole (<see cref="TextureCache.ManifestName"/> is the textures').
    /// </summary>
    public const string ManifestName = "files.json";

    /// <summary>The folder of the imports, in the cache folder.</summary>
    public const string FolderName = ImportedOutput.Folder;

    private const int ManifestVersion = 1;

    private readonly Dictionary<AssetGuid, CachedImport> _entries = [];

    /// <summary>The cache folder, its whole path; empty with no project, when nothing is cached.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>What went wrong reading or writing its record, which is never fatal: a file not cached is imported again.</summary>
    public string? Problem { get; private set; }

    /// <summary>Opens the cache folder in a project's folder, making it if it is not there, and reads what it holds.</summary>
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

    /// <summary>The folder a file's imports are written to, its whole path.</summary>
    public string FolderOf(AssetGuid id) => ImportedOutput.FolderOf(Root, id);

    /// <summary>Where what a file's import made under <paramref name="label"/> is, its whole path, whether or not it is there.</summary>
    public string ArtifactOf(AssetGuid id, string label, ImportedKind kind) => ImportedOutput.ArtifactOf(Root, id, label, kind);

    /// <summary>Where an image a file's import made is kept before it is imported, a PNG: what a build imports again for each platform.</summary>
    public string SourceOf(AssetGuid id, string label) =>
        Path.Combine(FolderOf(id), $"{id}.{label}{ImportedOutput.SourceExtension}");

    /// <summary>What is kept of an image a file's import made, read; null where it is not there, or cannot be read.</summary>
    /// <param name="id">The file's identity.</param>
    /// <param name="label">The image's label.</param>
    /// <param name="path">The image's path, <c>art/hero.ase#Sheet</c>, which what is said of its slices names.</param>
    public ImportedImageInfo? ImageOf(AssetGuid id, string label, string path)
    {
        try
        {
            string info = Path.Combine(FolderOf(id), $"{id}.{label}{ImportedOutput.InfoExtension}");
            return File.Exists(info) ? ImportedImageInfo.Read(File.ReadAllText(info), path) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What is kept of a sound a file's import made, read; null where it is not there, or cannot be read.</summary>
    /// <param name="id">The file's identity.</param>
    /// <param name="label">The sound's label.</param>
    public ImportedSoundInfo? SoundOf(AssetGuid id, string label)
    {
        try
        {
            string info = SoundInfoOf(id, label);
            return File.Exists(info) ? ImportedSoundInfo.Read(File.ReadAllText(info)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What is kept of a mesh a file's import made, read; null where it is not there, or cannot be read.</summary>
    /// <param name="id">The file's identity.</param>
    /// <param name="label">The mesh's label.</param>
    public ImportedMeshInfo? MeshOf(AssetGuid id, string label)
    {
        try
        {
            string info = Path.Combine(FolderOf(id), $"{id}.{label}{ImportedOutput.MeshInfoExtension}");
            return File.Exists(info) ? ImportedMeshInfo.Read(File.ReadAllText(info)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A clip a file's import made, read; null where it is not there, or cannot be read.</summary>
    public AnimationClipDocument? ClipOf(AssetGuid id, string label)
    {
        try
        {
            string clip = ArtifactOf(id, label, ImportedKind.Clip);
            return File.Exists(clip) ? AnimationClipDocument.Parse(File.ReadAllText(clip)) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }

    /// <summary>How many entities a prefab a file's import made has, as it was built; null where it is not there, or cannot be read.</summary>
    public int? EntitiesOf(AssetGuid id, string label)
    {
        try
        {
            string prefab = ArtifactOf(id, label, ImportedKind.Prefab);
            if (!File.Exists(prefab))
            {
                return null;
            }

            using var stream = new FileStream(prefab, FileMode.Open, FileAccess.Read);
            return SceneJson.Read(stream).Entities.Count;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SceneFormatException)
        {
            return null;
        }
    }

    /// <summary>What the cache holds of a file, current or not; null for nothing.</summary>
    public CachedImport? Of(AssetGuid id) => _entries.GetValueOrDefault(id);

    /// <summary>
    /// What the cache holds of a file if it is current (see the remarks), judged by its source's length
    /// and time: null where they differ, and the file is imported again.
    /// </summary>
    /// <param name="id">The file's identity.</param>
    /// <param name="source">The file, its whole path.</param>
    /// <param name="importer">Its importer now.</param>
    /// <param name="settings">What its sidecar keeps of its settings now; empty for nothing set.</param>
    public CachedImport? Current(AssetGuid id, string source, ImporterInfo importer, string settings)
    {
        if (Root.Length == 0 || _entries.GetValueOrDefault(id) is not { } held || !Made(held, id, importer, settings))
        {
            return null;
        }

        return Unchanged(source, held.Length, held.Written) ? held : null;
    }

    /// <summary>Writes down what a file's import was made from, and saves the record.</summary>
    public void Record(AssetGuid id, CachedImport entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (Root.Length == 0)
        {
            return;
        }

        _entries[id] = entry;
        Write();
    }

    /// <summary>A file read beside an import, as it is now.</summary>
    public static CachedRead ReadNow(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? new CachedRead(path, file.Length, file.LastWriteTimeUtc) : new CachedRead(path, -1, default);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new CachedRead(path, -1, default);
        }
    }

    /// <summary>Whether a file is as long, and was written when, it says.</summary>
    private static bool Unchanged(string path, long length, DateTime written)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists ? file.Length == length && file.LastWriteTimeUtc == written : length < 0;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether what the cache holds was made by this importer, so set, from what it read as it is, and is there.</summary>
    private bool Made(CachedImport held, AssetGuid id, ImporterInfo importer, string settings) =>
        held.Importer == importer.Name
        && held.Version == importer.Version
        && held.Settings == settings
        && held.Reads.All(read => Unchanged(read.Path, read.Length, read.Written))
        && held.Outputs.All(made => File.Exists(ArtifactOf(id, made.Label, made.Kind))
            && (made.Kind != ImportedKind.Image || File.Exists(SourceOf(id, made.Label)))
            && (made.Kind != ImportedKind.Sound || File.Exists(SoundInfoOf(id, made.Label))));

    /// <summary>Where what is kept of a sound a file's import made is.</summary>
    private string SoundInfoOf(AssetGuid id, string label) =>
        Path.Combine(FolderOf(id), $"{id}.{label}{ImportedOutput.SoundInfoExtension}");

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
                || !root.TryGetProperty("files", out JsonElement files))
            {
                // Another build's record: every file is imported again, which is what a cache is for.
                return;
            }

            foreach (JsonProperty file in files.EnumerateObject())
            {
                if (AssetGuid.Parse(file.Name) is { Known: true } id)
                {
                    _entries[id] = Entry(file.Value);
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            // A record that cannot be read is no record: every file is imported again.
            _entries.Clear();
            Problem = $"{ManifestName} could not be read, so every imported file is imported again: {error.Message}";
        }
    }

    private static CachedImport Entry(JsonElement held) => new(
        held.GetProperty("source").GetString() ?? string.Empty,
        held.GetProperty("length").GetInt64(),
        new DateTime(held.GetProperty("written").GetInt64(), DateTimeKind.Utc),
        held.GetProperty("hash").GetString() ?? string.Empty,
        held.GetProperty("importer").GetString() ?? string.Empty,
        held.GetProperty("version").GetInt32(),
        held.GetProperty("settings").GetString() ?? string.Empty,
        [.. held.GetProperty("reads").EnumerateArray().Select(read => new CachedRead(
            read.GetProperty("path").GetString() ?? string.Empty,
            read.GetProperty("length").GetInt64(),
            new DateTime(read.GetProperty("written").GetInt64(), DateTimeKind.Utc)))],
        [.. held.GetProperty("outputs").EnumerateArray().Select(made => (
            made.GetProperty("label").GetString() ?? string.Empty,
            Enum.Parse<ImportedKind>(made.GetProperty("kind").GetString() ?? string.Empty)))],
        [.. held.GetProperty("warnings").EnumerateArray().Select(said => said.GetString() ?? string.Empty)]);

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(Root);
            string partial = Manifest + ".partial";
            using (var stream = new FileStream(partial, FileMode.Create, FileAccess.Write))
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                writer.WriteStartObject();
                writer.WriteNumber("version", ManifestVersion);
                writer.WriteStartObject("files");
                foreach ((AssetGuid id, CachedImport entry) in _entries.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal))
                {
                    writer.WriteStartObject(id.ToString());
                    writer.WriteString("source", entry.Source);
                    writer.WriteNumber("length", entry.Length);
                    writer.WriteNumber("written", entry.Written.Ticks);
                    writer.WriteString("hash", entry.Hash);
                    writer.WriteString("importer", entry.Importer);
                    writer.WriteNumber("version", entry.Version);
                    writer.WriteString("settings", entry.Settings);
                    writer.WriteStartArray("reads");
                    foreach (CachedRead read in entry.Reads)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("path", read.Path);
                        writer.WriteNumber("length", read.Length);
                        writer.WriteNumber("written", read.Written.Ticks);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteStartArray("outputs");
                    foreach ((string label, ImportedKind kind) in entry.Outputs)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("label", label);
                        writer.WriteString("kind", kind.ToString());
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteStartArray("warnings");
                    foreach (string warning in entry.Warnings)
                    {
                        writer.WriteStringValue(warning);
                    }

                    writer.WriteEndArray();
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
