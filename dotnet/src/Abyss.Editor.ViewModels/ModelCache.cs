using System.Security.Cryptography;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A file a model reads beside it - a glTF's buffer in a <c>.bin</c> of its own - as it was when the model was imported.</summary>
/// <param name="Path">The file, by its path under the asset root.</param>
/// <param name="Length">Its length then, in bytes.</param>
/// <param name="Written">When it was last written then.</param>
public sealed record CachedBeside(string Path, long Length, DateTime Written);

/// <summary>
/// What the cache holds of one model: its source and the files read beside it, as they were then,
/// the settings and importer that made its meshes, what they made, and the prefab made from it.
/// </summary>
/// <param name="Source">The source's path under the asset root.</param>
/// <param name="Length">The source's length then, in bytes.</param>
/// <param name="Written">When the source had last been written.</param>
/// <param name="Beside">The files read beside the source.</param>
/// <param name="Hash">The SHA-256 of the source and each file beside it, in hexadecimal.</param>
/// <param name="Meshes">The settings that made its meshes; see <see cref="ImportSettings.MeshSettings"/>.</param>
/// <param name="Importer">The importer's version; see <see cref="ModelImporter.Version"/>.</param>
/// <param name="Made">What the import made.</param>
/// <param name="KeepsHierarchy">Whether its prefab keeps its own root above the file's single top node; see <see cref="ImportSettings.KeepsHierarchy"/>.</param>
/// <param name="Prefab">The <see cref="Abyss.Core.Scenes.ModelPrefab.Version"/> that made its prefab; zero when none could be made.</param>
/// <param name="Clips">Its clip import settings, as <see cref="ClipSettings.ToJson"/> writes them; empty for the defaults.</param>
/// <param name="Materials">The material remap its prefab used, as <see cref="MaterialRemap.ToJson"/> writes it; empty for the model's own.</param>
/// <param name="Baked">What baked its meshes, as <see cref="ModelCache.BakedKey"/> writes it; empty for nothing.</param>
/// <param name="Unfound">The images its prefab was made without, as the model names them, one per line, rebuilt in when one is added to the project; empty for none.</param>
/// <param name="CastsShadows">Whether its prefab's meshes cast shadows; see <see cref="ImportSettings.CastsShadows"/>.</param>
/// <param name="ReceivesShadows">Whether shadows fall on its prefab's meshes; see <see cref="ImportSettings.ReceivesShadows"/>.</param>
/// <param name="Scene">
/// The scene format its prefab was written in (<see cref="Abyss.Core.Scenes.SceneDocument.CurrentVersion"/>
/// at the time); zero when none was made or the record predates the field. A prefab in another format
/// is made again, since the reader takes only its own.
/// </param>
/// <param name="Packed">
/// The image files its import packed roughness and metalness maps from, as they were then; the
/// model is imported again when one changes. Null or empty for none.
/// </param>
public sealed record CachedModel(
    string Source,
    long Length,
    DateTime Written,
    IReadOnlyList<CachedBeside> Beside,
    string Hash,
    ImportSettings Meshes,
    uint Importer,
    ImportedModel Made,
    bool KeepsHierarchy = false,
    uint Prefab = 0,
    string Clips = "",
    string Materials = "",
    string Baked = "",
    string Unfound = "",
    bool CastsShadows = true,
    bool ReceivesShadows = true,
    int Scene = 0,
    IReadOnlyList<CachedBeside>? Packed = null)
{
    /// <summary>
    /// Whether its import is what <paramref name="settings"/> and <paramref name="clips"/> would make:
    /// its meshes, and its clips - which, for a model with skins or clips, also name what they move
    /// from the root its prefab has, so they are made again as Preserve Hierarchy changes.
    /// </summary>
    /// <param name="settings">Its settings now.</param>
    /// <param name="clips">How its clips are imported now.</param>
    /// <param name="animated">Whether its import made skins or clips: an <c>.abyanim</c> beside it.</param>
    public bool Imports(ImportSettings settings, ClipSettings clips, bool animated) =>
        Meshes == settings.MeshSettings()
        && Clips == (clips.ToJson() ?? string.Empty)
        && (!animated || KeepsHierarchy == settings.KeepsHierarchy);
}

/// <summary>
/// The models in the project's <c>cache</c> folder: each model's meshes as Bevy keeps them, made by
/// the engine's importer, and a record of what each was made from. <see cref="TextureCache"/> for
/// models.
/// </summary>
/// <remarks>
/// <para>
/// One file per model, by identity (<c>models/b6/b612....abymesh</c>), so a renamed or moved model
/// keeps its import. Beside it are the engine's description of its nodes, materials and textures,
/// each texture it carries, and the editor's prefab of it (<see cref="ModelImporter"/>);
/// <c>models.json</c>, beside the textures' record, says what each was made from. A model is current
/// when this importer made it with its current settings from its source and side files as they are
/// (compared by length and write time, then by hash when those differ), and this build made its
/// prefab with its current settings.
/// </para>
/// <para>Interface thread.</para>
/// </remarks>
public sealed class ModelCache
{
    /// <summary>The record of what each model was made from, in the cache folder.</summary>
    public const string ManifestName = "models.json";

    private const int ManifestVersion = 1;

    private readonly Dictionary<AssetGuid, CachedModel> _entries = [];

    /// <summary>The cache folder, its whole path; empty with no project, when nothing is cached.</summary>
    public string Root { get; private set; } = string.Empty;

    /// <summary>What went wrong opening or writing it, which is never fatal: a model not cached is not drawn, and the editor imports it again.</summary>
    public string? Problem { get; private set; }

    /// <summary>How many models it holds.</summary>
    public int Count => _entries.Count;

    /// <summary>Opens the cache folder in a project's folder, making it and its <c>.gitignore</c> if they are not there, and reads what it holds of models.</summary>
    /// <param name="home">The project's folder, which holds <c>assets</c>; empty for none, which caches nothing.</param>
    /// <returns>Whether there is a cache to use.</returns>
    public bool Open(string home)
    {
        ArgumentNullException.ThrowIfNull(home);

        _entries.Clear();
        Problem = null;
        Root = string.Empty;

        if (TextureCache.MakeFolder(home, out string? problem) is not { } root)
        {
            Problem = problem;
            return false;
        }

        Root = root;
        Read();
        return true;
    }

    /// <summary>Where a model's import is, its whole path, whether or not it is there yet.</summary>
    /// <param name="id">The model's identity.</param>
    public string ArtifactOf(AssetGuid id) => ModelImporter.ArtifactOf(Root, id);

    /// <summary>What the cache holds of a model, current or not; null for nothing.</summary>
    public CachedModel? Of(AssetGuid id) => _entries.GetValueOrDefault(id);

    /// <summary>
    /// What the cache holds of a model if it is current: made by this importer, with these
    /// settings, from the source and each file beside it as their lengths and the times they were
    /// written say they are now, and the import still there. Null when it is not, or when only the
    /// hash could say.
    /// </summary>
    /// <param name="id">The model's identity.</param>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="settings">The settings it has now.</param>
    /// <param name="clips">How its clips are imported now; null for the defaults.</param>
    /// <param name="materials">What its materials are drawn as now; null for the model's own.</param>
    public CachedModel? Current(AssetGuid id, string root, ImportSettings settings, ClipSettings? clips = null, MaterialRemap? materials = null)
    {
        if (Root.Length == 0 || _entries.GetValueOrDefault(id) is not { } held)
        {
            return null;
        }

        if (held.Importer != ModelImporter.Version || !File.Exists(ArtifactOf(id))
            || !held.Imports(settings, clips ?? ClipSettings.Default, File.Exists(ModelImporter.AnimationOf(ArtifactOf(id)))))
        {
            return null;
        }

        if (held.Prefab != Abyss.Core.Scenes.ModelPrefab.Version || held.Scene != Abyss.Core.Scenes.SceneDocument.CurrentVersion
            || held.KeepsHierarchy != settings.KeepsHierarchy
            || held.CastsShadows != settings.CastsShadows || held.ReceivesShadows != settings.ReceivesShadows
            || held.Materials != (materials ?? MaterialRemap.None).ToJson()
            || !File.Exists(ModelImporter.PrefabOf(ArtifactOf(id))))
        {
            return null;
        }

        try
        {
            return Unchanged(root, held.Source, held.Length, held.Written)
                && held.Beside.All(beside => Unchanged(root, beside.Path, beside.Length, beside.Written))
                && PackedUnchanged(root, held)
                && BesideOf(root, held.Source).SequenceEqual(held.Beside.Select(beside => beside.Path), StringComparer.OrdinalIgnoreCase)
                ? held
                : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// What bakers baked a model, each by its name and version, as its record keeps it: a line
    /// each, the name, a tab and the version, in the names' order; empty for none.
    /// </summary>
    public static string BakedKey(IEnumerable<BakerInfo> bakers)
    {
        ArgumentNullException.ThrowIfNull(bakers);
        return string.Join('\n', bakers.OrderBy(baker => baker.Name, StringComparer.Ordinal).Select(baker => $"{baker.Name}\t{baker.Version}"));
    }

    /// <summary>Writes down what a model's import was made from, and saves the record.</summary>
    public void Record(AssetGuid id, CachedModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (Root.Length == 0)
        {
            return;
        }

        _entries[id] = entry;
        Write();
    }

    /// <summary>
    /// The files a model reads beside it, by their paths under the asset root: a glTF's buffers
    /// held in files of their own rather than in it, as Bevy's loader finds them - relative to the
    /// glTF, their URIs percent-decoded - and an OBJ's <c>.mtl</c> (<see cref="LibraryOf"/>).
    /// None for a <c>.glb</c>, whose buffers are inside it, nor an FBX, which carries its
    /// materials; and none that would be outside the asset root. Any thread.
    /// </summary>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="source">The model, by its path under the asset root.</param>
    public static IReadOnlyList<string> BesideOf(string root, string source)
    {
        if (source.EndsWith(".obj", StringComparison.OrdinalIgnoreCase))
        {
            return LibraryOf(root, source) is string library ? [library] : [];
        }

        if (!source.EndsWith(".gltf", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        try
        {
            using JsonDocument gltf = JsonDocument.Parse(File.ReadAllBytes(OnDisk(root, source)));
            if (!gltf.RootElement.TryGetProperty("buffers", out JsonElement buffers) || buffers.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            string folder = Path.GetDirectoryName(source.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
            var found = new List<string>();
            foreach (JsonElement buffer in buffers.EnumerateArray())
            {
                if (!buffer.TryGetProperty("uri", out JsonElement uri) || uri.GetString() is not { } said
                    || said.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string whole = Path.GetFullPath(Path.Combine(root, folder, Uri.UnescapeDataString(said)));
                string relative = Path.GetRelativePath(root, whole);
                if (!relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                {
                    found.Add(relative.Replace(Path.DirectorySeparatorChar, '/'));
                }
            }

            return found;
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The <c>.mtl</c> an OBJ's materials are read from, by its path under the asset root, as ufbx
    /// finds it (ufbx 0.23.1, <c>ufbx.c:17740-17746</c> and <c>:17975-18000</c>): the one its last
    /// <c>mtllib</c> line names, relative to it, where that is there, and otherwise the
    /// <c>.mtl</c> of its own name beside it; null for neither, or one outside the asset root. Any
    /// thread.
    /// </summary>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="source">The OBJ, by its path under the asset root.</param>
    public static string? LibraryOf(string root, string source)
    {
        string? named = null;
        try
        {
            foreach (string line in File.ReadLines(OnDisk(root, source)))
            {
                string said = line.TrimStart();
                if (said.Length > 7 && said.StartsWith("mtllib", StringComparison.Ordinal) && char.IsWhiteSpace(said[6]))
                {
                    named = said[7..].Trim();
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        string folder = Path.GetDirectoryName(source.Replace('/', Path.DirectorySeparatorChar)) ?? string.Empty;
        string? Under(string name)
        {
            string whole = Path.GetFullPath(Path.Combine(root, folder, name));
            string relative = Path.GetRelativePath(root, whole);
            return File.Exists(whole) && !relative.StartsWith("..", StringComparison.Ordinal) && !Path.IsPathRooted(relative)
                ? relative.Replace(Path.DirectorySeparatorChar, '/')
                : null;
        }

        if (named is { Length: > 0 } && File.Exists(Path.Combine(root, folder, named)))
        {
            return Under(named);
        }

        return Under(Path.ChangeExtension(Path.GetFileName(source), ".mtl"));
    }

    /// <summary>The SHA-256 of a model's source and each file beside it, in that order, in hexadecimal. Any thread.</summary>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="source">The model, by its path under the asset root.</param>
    /// <param name="beside">The files beside it, by their paths under the asset root.</param>
    public static string HashOf(string root, string source, IReadOnlyList<string> beside)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string file in beside.Prepend(source))
        {
            hash.AppendData(File.ReadAllBytes(OnDisk(root, file)));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>A file under the asset root, its whole path.</summary>
    public static string OnDisk(string root, string path) => Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The image files the import at <paramref name="artifact"/> of <paramref name="source"/> packed
    /// maps from, as they are now, by their paths under the asset root: each its description says a
    /// packed texture was made from, in a file of its own under the root. Any thread.
    /// </summary>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="source">The model, by its path under the asset root.</param>
    /// <param name="artifact">Its import, its whole path.</param>
    /// <exception cref="IOException">Its description cannot be read.</exception>
    public static IReadOnlyList<CachedBeside> PackedOf(string root, string source, string artifact)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(artifact);

        Abyss.Core.Scenes.ModelDescription described;
        try
        {
            described = Abyss.Core.Scenes.ModelDescription.Read(ModelImporter.DescriptionOf(artifact));
        }
        catch (Exception unread) when (unread is JsonException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new IOException($"{source}'s description could not be read: {unread.Message}", unread);
        }

        var packed = new List<CachedBeside>();
        foreach (int from in described.Textures.SelectMany(texture => texture.PackedFrom).Distinct())
        {
            if (from < 0 || from >= described.Textures.Count
                || described.Textures[from] is not { File: { } file, Problem: null }
                || Abyss.Core.Scenes.ModelPrefab.BesideOf(source, file) is not { } path
                || packed.Exists(known => string.Equals(known.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var image = new FileInfo(OnDisk(root, path));
            if (image.Exists)
            {
                packed.Add(new CachedBeside(path, image.Length, image.LastWriteTimeUtc));
            }
        }

        return packed;
    }

    /// <summary>Whether every image a model's import packed maps from is as it was then. Any thread.</summary>
    /// <param name="root">The asset root, its whole path.</param>
    /// <param name="held">What the cache holds of the model.</param>
    public static bool PackedUnchanged(string root, CachedModel held)
    {
        ArgumentNullException.ThrowIfNull(held);
        return (held.Packed ?? []).All(image => Unchanged(root, image.Path, image.Length, image.Written));
    }

    private static bool Unchanged(string root, string path, long length, DateTime written)
    {
        var file = new FileInfo(OnDisk(root, path));
        return file.Exists && file.Length == length && file.LastWriteTimeUtc == written;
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
                || !root.TryGetProperty("models", out JsonElement models))
            {
                // Another build's record: every model is imported again, which is what a cache is for.
                return;
            }

            foreach (JsonProperty model in models.EnumerateObject())
            {
                if (Entry(model.Value) is { } entry && AssetGuid.Parse(model.Name) is { Known: true } id)
                {
                    _entries[id] = entry;
                }
            }
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            // A record that cannot be read is no record: every model is imported again.
            _entries.Clear();
            Problem = $"{ManifestName} could not be read, so every model is imported again: {error.Message}";
        }
    }

    private static CachedModel? Entry(JsonElement held)
    {
        JsonElement made = held.GetProperty("made");
        uint[] meshes = [.. held.GetProperty("meshes").EnumerateArray().Select(number => number.GetUInt32())];
        if (meshes.Length != 9)
        {
            return null;
        }

        return new CachedModel(
            held.GetProperty("source").GetString() ?? string.Empty,
            held.GetProperty("length").GetInt64(),
            new DateTime(held.GetProperty("written").GetInt64(), DateTimeKind.Utc),
            [.. held.GetProperty("beside").EnumerateArray().Select(beside => new CachedBeside(
                beside.GetProperty("path").GetString() ?? string.Empty,
                beside.GetProperty("length").GetInt64(),
                new DateTime(beside.GetProperty("written").GetInt64(), DateTimeKind.Utc)))],
            held.GetProperty("hash").GetString() ?? string.Empty,
            new ImportSettings(
                (ImportAxes)meshes[0],
                default,
                default,
                default,
                Scale: meshes[1],
                IndexFormat: (ImportIndexFormat)meshes[2],
                Normals: (ImportNormals)meshes[3],
                SmoothingAngle: meshes[4],
                Tangents: (ImportTangents)meshes[5],
                BlendShapes: meshes[6],
                BlendShapeNormals: (ImportShapeNormals)meshes[7],
                ImportCameras: meshes[8]),
            held.GetProperty("importer").GetUInt32(),
            new ImportedModel(
                made.GetProperty("meshes").GetUInt32(),
                made.GetProperty("withoutTangents").GetUInt32(),
                made.GetProperty("vertices").GetUInt64(),
                made.GetProperty("triangles").GetUInt64(),
                made.GetProperty("bytes").GetUInt64(),
                made.GetProperty("textures").GetUInt32(),
                made.GetProperty("texturesRefused").GetUInt32(),
                made.GetProperty("shapes").GetUInt32()),
            held.GetProperty("keepsHierarchy").GetBoolean(),
            held.GetProperty("prefab").GetUInt32(),
            held.TryGetProperty("clips", out JsonElement clips) ? clips.GetString() ?? string.Empty : string.Empty,
            held.TryGetProperty("materials", out JsonElement materials) ? materials.GetString() ?? string.Empty : string.Empty,
            held.TryGetProperty("baked", out JsonElement baked) ? baked.GetString() ?? string.Empty : string.Empty,
            held.TryGetProperty("unfound", out JsonElement unfound) ? unfound.GetString() ?? string.Empty : string.Empty,
            !held.TryGetProperty("castsShadows", out JsonElement casts) || casts.ValueKind != JsonValueKind.False,
            !held.TryGetProperty("receivesShadows", out JsonElement receives) || receives.ValueKind != JsonValueKind.False,
            held.TryGetProperty("scene", out JsonElement scene) && scene.TryGetInt32(out int format) ? format : 0,
            held.TryGetProperty("packed", out JsonElement packed)
                ? [.. packed.EnumerateArray().Select(image => new CachedBeside(
                    image.GetProperty("path").GetString() ?? string.Empty,
                    image.GetProperty("length").GetInt64(),
                    new DateTime(image.GetProperty("written").GetInt64(), DateTimeKind.Utc)))]
                : null);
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
                writer.WriteStartObject("models");

                foreach ((AssetGuid id, CachedModel entry) in _entries.OrderBy(pair => pair.Key.ToString(), StringComparer.Ordinal))
                {
                    writer.WriteStartObject(id.ToString());
                    writer.WriteString("source", entry.Source);
                    writer.WriteNumber("length", entry.Length);
                    writer.WriteNumber("written", entry.Written.Ticks);
                    writer.WriteStartArray("beside");
                    foreach (CachedBeside beside in entry.Beside)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("path", beside.Path);
                        writer.WriteNumber("length", beside.Length);
                        writer.WriteNumber("written", beside.Written.Ticks);
                        writer.WriteEndObject();
                    }

                    writer.WriteEndArray();
                    writer.WriteString("hash", entry.Hash);
                    writer.WriteStartArray("meshes");
                    ImportSettings meshes = entry.Meshes;
                    foreach (uint number in (ReadOnlySpan<uint>)[(uint)meshes.Axes, meshes.Scale, (uint)meshes.IndexFormat, (uint)meshes.Normals, meshes.SmoothingAngle, (uint)meshes.Tangents, meshes.BlendShapes, (uint)meshes.BlendShapeNormals, meshes.ImportCameras])
                    {
                        writer.WriteNumberValue(number);
                    }

                    writer.WriteEndArray();
                    writer.WriteNumber("importer", entry.Importer);
                    writer.WriteStartObject("made");
                    writer.WriteNumber("meshes", entry.Made.Meshes);
                    writer.WriteNumber("withoutTangents", entry.Made.WithoutTangents);
                    writer.WriteNumber("vertices", entry.Made.Vertices);
                    writer.WriteNumber("triangles", entry.Made.Triangles);
                    writer.WriteNumber("bytes", entry.Made.Bytes);
                    writer.WriteNumber("textures", entry.Made.Textures);
                    writer.WriteNumber("texturesRefused", entry.Made.TexturesRefused);
                    writer.WriteNumber("shapes", entry.Made.Shapes);
                    writer.WriteEndObject();
                    writer.WriteBoolean("keepsHierarchy", entry.KeepsHierarchy);
                    if (!entry.CastsShadows)
                    {
                        writer.WriteBoolean("castsShadows", false);
                    }

                    if (!entry.ReceivesShadows)
                    {
                        writer.WriteBoolean("receivesShadows", false);
                    }

                    writer.WriteNumber("prefab", entry.Prefab);
                    writer.WriteNumber("scene", entry.Scene);
                    if (entry.Clips.Length > 0)
                    {
                        writer.WriteString("clips", entry.Clips);
                    }

                    if (entry.Materials.Length > 0)
                    {
                        writer.WriteString("materials", entry.Materials);
                    }

                    if (entry.Baked.Length > 0)
                    {
                        writer.WriteString("baked", entry.Baked);
                    }

                    if (entry.Unfound.Length > 0)
                    {
                        writer.WriteString("unfound", entry.Unfound);
                    }

                    if (entry.Packed is { Count: > 0 } packed)
                    {
                        writer.WriteStartArray("packed");
                        foreach (CachedBeside image in packed)
                        {
                            writer.WriteStartObject();
                            writer.WriteString("path", image.Path);
                            writer.WriteNumber("length", image.Length);
                            writer.WriteNumber("written", image.Written.Ticks);
                            writer.WriteEndObject();
                        }

                        writer.WriteEndArray();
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
