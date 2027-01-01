using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Abyss.Core.Scenes;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>What an import of a model made: how many meshes, vertices and triangles, the bytes they take, the textures it carries and its blend shapes.</summary>
/// <remarks>Laid out to match the engine's own <c>ImportedModel</c>, forty-eight bytes.</remarks>
/// <param name="Meshes">How many meshes it has: a glTF primitive each.</param>
/// <param name="WithoutTangents">How many of its meshes of triangles have no tangents although they were asked for: a mesh with no texture coordinates, which MikkTSpace has nothing to work from.</param>
/// <param name="Vertices">How many vertices all its meshes have.</param>
/// <param name="Triangles">How many triangles all its meshes of triangles have.</param>
/// <param name="Bytes">How many bytes all its meshes' vertices and indices take.</param>
/// <param name="Textures">How many textures it carries inside it were imported beside its meshes.</param>
/// <param name="TexturesRefused">How many it carries could not be, each one's reason in its description; see <see cref="Scenes.ModelDescription"/>.</param>
/// <param name="Shapes">How many blend shapes all its meshes keep.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct ImportedModel(
    uint Meshes,
    uint WithoutTangents,
    ulong Vertices,
    ulong Triangles,
    ulong Bytes,
    uint Textures = 0,
    uint TexturesRefused = 0,
    uint Shapes = 0);

/// <summary>One mesh of an imported model, as its file's tables describe it.</summary>
/// <param name="Label">Its label in the model, <c>Meshes/Frame</c>, as a scene names it after the model's path.</param>
/// <param name="Name">The name the file gives the mesh it is part of, or nothing.</param>
/// <param name="Topology">What its vertices make, in words: <c>triangles</c>, <c>triangle strip</c>, <c>lines</c>, <c>line strip</c> or <c>points</c>.</param>
/// <param name="Vertices">How many vertices it has.</param>
/// <param name="Indices">How many indices it has.</param>
/// <param name="IndexBytes">How many bytes an index takes: 2, 4, or none for a mesh with no indices.</param>
/// <param name="Streams">What each of its vertices holds, in words: <c>position</c>, <c>normal</c>, <c>UV0</c>, <c>tangent</c> and so on.</param>
/// <param name="Bytes">How many bytes its vertices and indices take.</param>
/// <param name="Min">The corner of its bounding box with the smallest coordinates.</param>
/// <param name="Max">The corner with the largest.</param>
public sealed record ImportedMesh(
    string Label,
    string Name,
    string Topology,
    uint Vertices,
    uint Indices,
    uint IndexBytes,
    IReadOnlyList<string> Streams,
    ulong Bytes,
    Vector3 Min,
    Vector3 Max)
{
    /// <summary>How many triangles it draws: none for lines or points.</summary>
    public uint Triangles
    {
        get
        {
            uint corners = IndexBytes == 0 ? Vertices : Indices;
            return Topology switch
            {
                "triangles" => corners / 3,
                "triangle strip" => corners > 2 ? corners - 2 : 0,
                _ => 0,
            };
        }
    }

    /// <summary>The size of its bounding box.</summary>
    public Vector3 Size => Max - Min;

    /// <summary>Its blend shapes' names, in their order; none where it has none.</summary>
    public IReadOnlyList<string> Shapes { get; init; } = [];
}

/// <summary>
/// The engine's model importer: a model's file - glTF, FBX or OBJ - and its settings in, an
/// <c>.abymesh</c> file of its meshes out, each as Bevy keeps it, its normals and tangents made once;
/// and what such a file holds.
/// </summary>
/// <remarks>
/// <b>No world, and any thread</b>, as <see cref="TextureImporter"/>: the editor runs as many at once
/// as it has threads to spare and tells the world of each as it lands
/// (<see cref="World.UseImportedModel"/>). A game built from the project never imports anything.
/// </remarks>
public static unsafe class ModelImporter
{
    /// <summary>The extension an imported model's file has.</summary>
    public const string Extension = ".abymesh";

    /// <summary>The folder beside a project's assets its imports are kept in.</summary>
    public const string CacheFolder = "cache";

    /// <summary>The kinds of file the importer reads: glTF, as text or binary, and FBX and OBJ, which ufbx reads.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".gltf", ".glb", ".fbx", ".obj"];

    /// <summary>Whether a file under the asset root is a model this importer reads.</summary>
    public static bool IsModel(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Where a model's import is kept in a cache: <c>models/b6/&lt;id&gt;.abymesh</c>.</summary>
    /// <param name="cache">The cache folder, its whole path.</param>
    /// <param name="id">The model's identity.</param>
    public static string ArtifactOf(string cache, AssetGuid id)
    {
        ArgumentNullException.ThrowIfNull(cache);

        string hex = id.ToString();
        return Path.Combine(cache, "models", hex[..2], hex + Extension);
    }

    /// <summary>Where an import's description of the model is: beside it, <c>&lt;id&gt;.json</c>.</summary>
    public static string DescriptionOf(string artifact) => Path.ChangeExtension(artifact, ".json");

    /// <summary>Where an import keeps a texture the model carries, the one at <paramref name="at"/> in its description: beside it, <c>&lt;id&gt;.Texture0.ktx2</c>.</summary>
    public static string TextureOf(string artifact, int at) => Path.ChangeExtension(artifact, $".Texture{at.ToString(CultureInfo.InvariantCulture)}.ktx2");

    /// <summary>Where the editor keeps the model's prefab, made of the description: beside it, <c>&lt;id&gt;.prefab</c>.</summary>
    public static string PrefabOf(string artifact) => Path.ChangeExtension(artifact, ".prefab");

    /// <summary>Where an import keeps the model's skins and clips: beside it, <c>&lt;id&gt;.abyanim</c>; there only for a model with either.</summary>
    public static string AnimationOf(string artifact) => Path.ChangeExtension(artifact, ".abyanim");

    /// <summary>What <paramref name="baker"/> baked of an import's meshes, beside it: <c>....abyss.physics3d.bake</c>; see <see cref="Schedule.BakeInEditor"/>.</summary>
    public static string BakedOf(string artifact, string baker) => Path.ChangeExtension(artifact, $".{baker}.bake");

    private static uint? _version;

    /// <summary>The importer's version: a model imported by any other is imported again.</summary>
    public static uint Version
    {
        get
        {
            if (_version is { } known)
            {
                return known;
            }

            uint version;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_model_importer_version(&version));
            _version = version;
            return version;
        }
    }

    /// <summary>
    /// Imports the meshes of <paramref name="source"/> as <paramref name="settings"/> say, into
    /// <paramref name="artifact"/>; and beside it, what the file says of its nodes, materials and
    /// textures (<see cref="DescriptionOf"/>) and each texture it carries (<see cref="TextureOf"/>).
    /// </summary>
    /// <param name="source">The model's file - glTF, FBX or OBJ - its whole path.</param>
    /// <param name="settings">How it is imported.</param>
    /// <param name="artifact">The <c>.abymesh</c> file to write, its whole path; written whole, its folder made.</param>
    /// <param name="clips">How its clips are imported, beside its meshes as an <c>.abyanim</c> file (<see cref="AnimationOf"/>); null for the defaults.</param>
    /// <param name="root">
    /// The asset root, its whole path: where an image whose roughness or metalness the import packs
    /// is found by its name nearest the model when it is neither where the file says nor beside the
    /// model, as <see cref="Scenes.ModelImages"/> finds one; null to look nowhere else.
    /// </param>
    /// <returns>What it made.</returns>
    /// <exception cref="AbyssException">The source cannot be read or is not a model, or the artifact cannot be written; the message says which and why.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static ImportedModel Import(string source, ImportSettings settings, string artifact, ClipSettings? clips = null, string? root = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        ImportedModel made;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_model_import(root, source, &settings, clips?.ToJson(), artifact, &made));
        return made;
    }

    /// <summary>
    /// Writes each image <paramref name="source"/> carries inside it into <paramref name="folder"/>,
    /// as it carries it - a PNG as a PNG, a JPEG as a JPEG, a TGA as the PNG it is read as - named by
    /// its texture's place in the model's description, <c>Texture0.png</c>: what Extract Materials writes out beside the
    /// material files it makes. Reads the whole file, so any thread but not every frame.
    /// </summary>
    /// <param name="source">The model's file, its whole path.</param>
    /// <param name="folder">Where the images go, its whole path; made if it is not there.</param>
    /// <param name="root">The asset root, its whole path, as for <see cref="Import"/>; null to look nowhere else.</param>
    /// <returns>How many it wrote.</returns>
    /// <exception cref="AbyssException">The source cannot be read, or an image cannot be written.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static int ExtractImages(string source, string folder, string? root = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(folder);

        uint written;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_model_extract_images(root, source, folder, &written));
        return (int)written;
    }

    /// <summary>
    /// Imports each texture the model file <paramref name="source"/> carries inside it again, for the
    /// GPUs <paramref name="target"/> names, beside <paramref name="artifact"/> where
    /// <see cref="TextureOf"/> puts them: the textures a game built for a phone ships of a model,
    /// whose meshes are the same for every GPU and are not made again.
    /// </summary>
    /// <param name="source">The model file, its whole path.</param>
    /// <param name="target">What its textures are imported for.</param>
    /// <param name="artifact">Where a mesh of this import would be, its whole path; its textures go beside it.</param>
    /// <param name="root">The asset root, its whole path, as for <see cref="Import"/>; null to look nowhere else.</param>
    /// <returns>How many were imported, and how many could not be.</returns>
    /// <exception cref="AbyssException">The source cannot be read.</exception>
    /// <exception cref="AbyssException">In a game's executable, which is built without what only the editor does (<see cref="AbyssStatus.NotInBuiltGame"/>).</exception>
    internal static (int Made, int Refused) ImportTextures(string source, ImportTarget target, string artifact, string? root = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        uint made;
        uint refused;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_model_import_textures(root, source, &target, artifact, &made, &refused));
        return ((int)made, (int)refused);
    }

    /// <summary>
    /// The clip <paramref name="clip"/> of the model imported as <paramref name="artifact"/> as the text of a
    /// clip file of its own, to save beside the model: each bone's position and scale as curves, its rotation
    /// as orientations, each blend shape's weight as a curve, and the clip's events, curves, sync markers,
    /// loop and root motion; the keys its neighbors make to within a tenth of a millimeter, or a twentieth of a
    /// degree, left out. It plays as the model's clip does, and a model imported again never reaches it.
    /// </summary>
    /// <exception cref="AbyssException">The model's clips cannot be read, or it has no clip of that name.</exception>
    internal static string ClipFileOf(string artifact, string clip)
    {
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentException.ThrowIfNullOrEmpty(clip);
        return World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_clip_file_of_model(artifact, clip, output, capacity, written),
            nameof(AbyssFfi.abyss_clip_file_of_model));
    }

    /// <summary>What an imported model holds, its meshes in the file's order, read from its tables alone.</summary>
    /// <exception cref="AbyssException">The file cannot be read, or is not one this build writes.</exception>
    public static IReadOnlyList<ImportedMesh> Contents(string artifact)
    {
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        string json = World.CallForText(
            (output, capacity, written) => AbyssFfi.abyss_model_contents(artifact, output, capacity, written),
            nameof(AbyssFfi.abyss_model_contents));
        using JsonDocument document = JsonDocument.Parse(json);
        var meshes = new List<ImportedMesh>();
        foreach (JsonElement mesh in document.RootElement.GetProperty("meshes").EnumerateArray())
        {
            meshes.Add(new ImportedMesh(
                mesh.GetProperty("label").GetString() ?? string.Empty,
                mesh.GetProperty("name").GetString() ?? string.Empty,
                mesh.GetProperty("topology").GetString() ?? string.Empty,
                mesh.GetProperty("vertices").GetUInt32(),
                mesh.GetProperty("indices").GetUInt32(),
                mesh.GetProperty("indexBytes").GetUInt32(),
                [.. mesh.GetProperty("streams").EnumerateArray().Select(stream => stream.GetString() ?? string.Empty)],
                mesh.GetProperty("bytes").GetUInt64(),
                Corner(mesh.GetProperty("min")),
                Corner(mesh.GetProperty("max")))
            {
                Shapes = mesh.TryGetProperty("shapes", out JsonElement shapes) && shapes.ValueKind == JsonValueKind.Array
                    ? [.. shapes.EnumerateArray().Select(shape => shape.GetString() ?? string.Empty)]
                    : [],
            });
        }

        return meshes;
    }

    /// <summary>
    /// The corners and triangles of the mesh labeled <paramref name="label"/> in an imported model,
    /// as <see cref="World.MeshGeometry"/> gives a loaded mesh's; null for one not a list of
    /// triangles. What a package bakes of a model as it is imported.
    /// </summary>
    /// <exception cref="AbyssException">The file cannot be read, or has no such mesh.</exception>
    public static MeshGeometry? GeometryOf(string artifact, string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(artifact);
        ArgumentException.ThrowIfNullOrEmpty(label);

        uint written;
        uint positionsTotal;
        uint indicesTotal;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_model_geometry(artifact, label, null, 0, &written, &positionsTotal, null, 0, &written, &indicesTotal, &found));
        if (found == 0)
        {
            return null;
        }

        var positions = new Vector3[positionsTotal];
        uint[] indices = new uint[indicesTotal];
        fixed (Vector3* corners = positions)
        {
            fixed (uint* triangles = indices)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_model_geometry(artifact, label, (float*)corners, positionsTotal, &written, &positionsTotal, triangles, indicesTotal, &written, &indicesTotal, &found));
            }
        }

        return new MeshGeometry(positions, indices);
    }

    private static Vector3 Corner(JsonElement corner) =>
        new(corner[0].GetSingle(), corner[1].GetSingle(), corner[2].GetSingle());

    /// <summary>
    /// Tells <paramref name="world"/> of a model's import and of each texture it carries, under the
    /// model's path and its label, <c>models/crate.gltf#Textures/Planks</c>: what a world draws a model
    /// from, since a model is never read from its source.
    /// </summary>
    /// <param name="world">The world to tell.</param>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="artifact">Its import, its whole path.</param>
    /// <exception cref="AbyssException">The import's tables, or a texture's import, cannot be read.</exception>
    /// <exception cref="IOException">Its description cannot be read.</exception>
    /// <exception cref="InvalidDataException">Its description is not one this build reads.</exception>
    public static void Use(World world, string path, string artifact)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        ModelDescription described = ModelDescription.Read(DescriptionOf(artifact));
        world.UseImportedModel(path, artifact);
        for (int at = 0; at < described.Textures.Count; at++)
        {
            ModelTexture texture = described.Textures[at];
            if (texture.File is null && texture.Problem is null)
            {
                world.UseImported($"{path}#{texture.Label}", TextureOf(artifact, at), texture.Settings);
            }
        }
    }

    /// <summary>
    /// Tells <paramref name="world"/> of every model under <paramref name="database"/>'s root that
    /// <paramref name="cache"/> holds an import of (see <see cref="Use"/>): what a game played from
    /// its folders draws its models from, the imports the editor made.
    /// </summary>
    /// <param name="world">The world to tell.</param>
    /// <param name="database">What every file under the asset root is called.</param>
    /// <param name="cache">The cache the imports are in, its whole path.</param>
    /// <returns>What could not be used, in words: each model with no import there, or one that cannot be read, which is not drawn.</returns>
    public static IReadOnlyList<string> UseCache(World world, AssetDatabase database, string cache)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(database);
        ArgumentException.ThrowIfNullOrEmpty(cache);

        var problems = new List<string>();
        foreach ((string path, AssetGuid id) in database.Files)
        {
            if (!IsModel(path) || !id.Known)
            {
                continue;
            }

            string artifact = ArtifactOf(cache, id);
            if (!File.Exists(artifact))
            {
                problems.Add($"{path} has not been imported, so it is not drawn: open the project in the editor to import it");
                continue;
            }

            try
            {
                Use(world, path, artifact);
            }
            catch (Exception error) when (error is AbyssException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                problems.Add($"{path}'s import could not be read, so it is not drawn: {error.Message}");
            }
        }

        return problems;
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Says the model at <paramref name="path"/> has been imported into <paramref name="artifact"/>:
    /// every mesh of it is read out of the import, on the engine's IO threads, and each already
    /// asked for is too, in place, under the id it has; and its materials are what the import says,
    /// at the next tick. A model is never read from its source, so one asked for before its import
    /// is told of draws nothing until then.
    /// </summary>
    /// <param name="path">The model, by its path under the asset root: the file, with no mesh named in it.</param>
    /// <param name="artifact">The import, its whole path.</param>
    /// <exception cref="AbyssException">The path names a mesh rather than a file, or the import's tables cannot be read; the path goes on waiting for one that can be.</exception>
    public void UseImportedModel(string path, string artifact)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentException.ThrowIfNullOrEmpty(artifact);

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_model_use_imported(_handle, path, artifact));
            Imported(path, artifact);
        }
    }
}
