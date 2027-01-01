using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A material as a file of its own: a <c>.mat</c> in a game's assets, which says what shader the
/// material runs and what its values are.
/// </summary>
/// <remarks>
/// <para>
/// It is loaded like any material, by <see cref="World.LoadMaterial(string)"/> with its path under the
/// asset root, and known by that path from then on: a scene names the file, and loading it twice gives
/// one material. It is JSON, read as soon as it is requested:
/// </para>
/// <code>
/// {
///   "abyssMaterial": 1,
///   "ids": { "base_texture": "6d33cf113bfc4cd183855291b38be3c0", "shader": "b612f1ee9f5e49a0b04e2e28e9f37485" },
///   "shader": "shaders/glow.wesl",
///   "textures": { "base_texture": "textures/stone.png" },
///   "values": { "glow_color": [1, 0.55, 0.15, 1], "speed": 2 }
/// }
/// </code>
/// <para>
/// <c>shader</c> is <c>standard</c>, Bevy's own surface, whose values are a <see cref="MaterialSpec"/>'s
/// fields by their engine names (<c>base_color</c>, <c>perceptual_roughness</c>), or a file in the game's
/// <c>shaders</c> folder, whose values use the shader's names. Values the file omits start at the
/// shader's defaults, and values the shader does not take are kept, so switching to another shader and
/// back restores them.
/// </para>
/// <para>
/// Each file it names is also named by identity, under <c>ids</c>, so a moved or renamed image or
/// shader is still found: the engine looks the identity up in the world's index
/// (<see cref="World.UseAssetIndex(AssetDatabase, AssetDatabase?)"/>) and falls back to the path when the
/// identity is unknown.
/// </para>
/// </remarks>
public static class MaterialFiles
{
    /// <summary>The extension a material file has.</summary>
    public const string Extension = ".mat";

    /// <summary>What a material file's <c>shader</c> says for Bevy's own surface.</summary>
    public const string Standard = "standard";

    /// <summary>The version of a material file this build writes; it reads this and every one before it.</summary>
    public const int Version = 1;

    /// <summary>
    /// Bevy's own surface's texture slots by the names a material file gives them, in the order the engine
    /// lists them (rust/crates/abyss-core/src/asset/material_file.rs, <c>STANDARD_TEXTURES</c>), each with its
    /// bit of <see cref="MaterialSpec.Uv1Textures"/>.
    /// </summary>
    internal static readonly (StandardTextures Texture, string Slot)[] StandardSlots =
    [
        (StandardTextures.Color, "base_color"),
        (StandardTextures.Emissive, "emissive"),
        (StandardTextures.MetallicRoughness, "metallic_roughness"),
        (StandardTextures.Normal, "normal_map"),
        (StandardTextures.Occlusion, "occlusion"),
    ];

    /// <summary>Every one of <see cref="StandardSlots"/> together: a bit past these is no slot this build has.</summary>
    internal const StandardTextures AllStandardTextures = StandardTextures.Color | StandardTextures.Emissive
        | StandardTextures.MetallicRoughness | StandardTextures.Normal | StandardTextures.Occlusion;

    /// <summary>What a new material file says: Bevy's own surface, as it starts - white.</summary>
    public const string New = "{\n  \"abyssMaterial\": 1,\n  \"shader\": \"standard\"\n}\n";

    /// <summary>Whether a path names a material file, by its extension.</summary>
    public static bool Is(string path) => path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The shader a material file's text says it runs, by its path in the game's folder -
    /// <c>shaders/glow.wesl</c> - and its identity where the file gives one; a null path for Bevy's
    /// own surface, and for text that is no material file.
    /// </summary>
    public static (string? Path, AssetGuid Id) ShaderOf(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var read = System.Text.Json.JsonDocument.Parse(json);
            System.Text.Json.JsonElement root = read.RootElement;
            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("shader", out System.Text.Json.JsonElement shader)
                || shader.ValueKind != System.Text.Json.JsonValueKind.String
                || shader.GetString() is not { } path
                || path == Standard)
            {
                return (null, AssetGuid.None);
            }

            AssetGuid id = root.TryGetProperty("ids", out System.Text.Json.JsonElement ids)
                && ids.ValueKind == System.Text.Json.JsonValueKind.Object
                && ids.TryGetProperty("shader", out System.Text.Json.JsonElement named)
                && named.ValueKind == System.Text.Json.JsonValueKind.String
                ? AssetGuid.Parse(named.GetString())
                : AssetGuid.None;
            return (path, id);
        }
        catch (System.Text.Json.JsonException)
        {
            return (null, AssetGuid.None);
        }
    }
}

public sealed unsafe partial class World
{
    /// <summary>
    /// Rereads a material file that has been loaded and returns its current material; null for a file
    /// not loaded, which is read when something asks for it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The editor calls this when a material file is saved. The material changes in place, so everything
    /// drawn with it shows the file's new contents, and values the file no longer has return to its
    /// shader's defaults. An unreadable file leaves the material as it was.
    /// </para>
    /// <para>
    /// A file that switches between Bevy's own surface and a game's shader becomes a new material, since
    /// those are different material types and an id has one type: everything drawn with the old one
    /// switches to the new one, which takes the path, and the world releases the old one, which goes
    /// once nothing else holds it. Switching from one shader to another keeps the id.
    /// </para>
    /// </remarks>
    /// <param name="path">Relative to the asset root.</param>
    /// <exception cref="AbyssException">The file cannot be read, or holds something invalid.</exception>
    public MaterialId? ReloadMaterial(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        ulong material;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_material_reload(_handle, path, &material));
        }

        return material == Assets.None ? null : new MaterialId(material);
    }

    /// <summary>A material as a material file says it, to be written to one.</summary>
    /// <remarks>
    /// Its shader, every value it holds now, and the images its slots hold by their paths. For one
    /// read out of a material file, what that file said that the shader does not take is kept; for
    /// any other - a model's, or one made in code - it is what a new file for it would say. An
    /// image made from pixels has no path, and its slot is written empty.
    /// </remarks>
    /// <exception cref="AbyssException">
    /// No material has that id, or a model's has not arrived yet; <see cref="StateOf(MaterialId)"/>
    /// says when it has.
    /// </exception>
    public string MaterialFileText(MaterialId material)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            return World.CallForText(
                (output, capacity, written) => AbyssFfi.abyss_material_file(_handle, material.Value, output, capacity, written),
                nameof(AbyssFfi.abyss_material_file));
        }
    }

    /// <summary>
    /// Tells the engine every file's identity and where it is now, and of what an importer made that has
    /// one of its own (<see cref="AssetDatabase.Parts"/>), replacing what it was told before:
    /// what a material file's references by identity are found through.
    /// </summary>
    /// <remarks>
    /// Told again whenever either database is read again, so a file moved or renamed is found where
    /// it is now. A game's shaders are named as a material file names them, under <c>shaders/</c>.
    /// </remarks>
    /// <param name="assets">The asset root's files.</param>
    /// <param name="shaders">The game's shaders folder's files, or null for none.</param>
    /// <exception cref="AbyssException">The world has been disposed of.</exception>
    public void UseAssetIndex(AssetDatabase assets, AssetDatabase? shaders = null)
    {
        ArgumentNullException.ThrowIfNull(assets);
        UseAssetIndex(assets.Files.Concat(assets.Parts), shaders?.Files);
    }

    /// <summary>
    /// Tells the engine every file's identity and where it is now, from lists of them: what the
    /// editor hands the world's thread, read while its databases may be read again on its own.
    /// </summary>
    /// <param name="assets">The asset root's files, by their paths under it.</param>
    /// <param name="shaders">The game's shaders folder's files, by their paths in it, a package's after its id, or null for none.</param>
    /// <exception cref="AbyssException">The world has been disposed of.</exception>
    public void UseAssetIndex(IEnumerable<(string Path, AssetGuid Id)> assets, IEnumerable<(string Path, AssetGuid Id)>? shaders = null)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ThrowIfDisposed();

        var index = new StringBuilder();
        foreach ((string path, AssetGuid id) in assets)
        {
            index.Append(id.ToString()).Append('\t').Append(path).Append('\n');
        }

        Dictionary<AssetGuid, string> shaderPaths = [];
        foreach ((string path, AssetGuid id) in shaders ?? [])
        {
            index.Append(id.ToString()).Append('\t').Append(PackagePath.ShaderNamed(path)).Append('\n');
            shaderPaths[id] = path;
        }

        // And kept here, for a shader's key to find its file by (LoadShader(ShaderAddress)).
        _shaderPaths = shaderPaths;

        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_asset_index_set(_handle, index.ToString()));
        }
    }

    /// <summary>
    /// Updates the paths of what the world loaded from a renamed or moved file or folder, each asset
    /// keeping its id: an entity drawn with a renamed material reports the new name, a scene saves it
    /// there, and editing the material writes to the file where it now is instead of recreating the old
    /// path.
    /// </summary>
    /// <remarks>
    /// A folder moves everything in it, and a model its parts (<c>models/a.gltf#Meshes/Frame</c>). The editor calls
    /// it for each file it renames or moves; a game that moves its own files should call it too.
    /// </remarks>
    /// <param name="from">The old path under the asset root: <c>materials/rock.mat</c>.</param>
    /// <param name="to">The new path.</param>
    /// <param name="shaders">Whether these are the game's shaders, named within their own folder: <c>water.wesl</c>.</param>
    /// <returns>How many of the world's assets moved.</returns>
    /// <exception cref="AbyssException">The world has been disposed.</exception>
    public int MoveAssetPaths(string from, string to, bool shaders = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        ThrowIfDisposed();

        uint moved;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_asset_paths_move(_handle, from, to, shaders ? 1u : 0u, &moved));
        }

        return (int)moved;
    }

    /// <summary>The identity each material file that is missing had, by its path, for a scene saved meanwhile to keep.</summary>
    private readonly Dictionary<string, AssetGuid> _missingIds = new(StringComparer.Ordinal);

    /// <summary>
    /// The material standing for the material file at <paramref name="path"/>, which is not there:
    /// drawn magenta and unlit, so what is drawn with it is seen to miss its material rather than
    /// not drawn at all. It keeps the file's path, and <paramref name="id"/> where one is given, so
    /// a scene saved meanwhile names the file as it did, and the file put back is read into it.
    /// One for each path; its state is <see cref="AssetState.Missing"/>.
    /// </summary>
    /// <param name="path">The material file, under the asset root: <c>materials/rock.mat</c>.</param>
    /// <param name="id">The identity the file had, as a scene names it, or none.</param>
    /// <exception cref="AbyssException">The path is no material file's, or the world has been disposed of.</exception>
    public MaterialId MissingMaterial(string path, AssetGuid id = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();

        ulong material;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_missing(_handle, path, &material));
        }

        if (id.Known)
        {
            _missingIds[path] = id;
        }

        return new MaterialId(material);
    }

    /// <summary>
    /// Has what was read from the material file at <paramref name="path"/>, or every one in a
    /// folder there, drawn as missing, the file deleted: each entity drawn with it is drawn with
    /// <see cref="MissingMaterial"/> of its path, until the file is back.
    /// </summary>
    /// <param name="path">The file or folder deleted, under the asset root.</param>
    /// <param name="id">The identity the file had, or none.</param>
    /// <returns>How many materials are missing now.</returns>
    /// <exception cref="AbyssException">The world has been disposed of.</exception>
    public int MarkMaterialsMissing(string path, AssetGuid id = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfDisposed();

        uint marked;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_materials_mark_missing(_handle, path, &marked));
        }

        if (id.Known && marked > 0)
        {
            _missingIds[path] = id;
        }

        return (int)marked;
    }

    /// <summary>The identity a material file that is missing had, as it was given; none where none was.</summary>
    internal AssetGuid MissingIdOf(string path) => _missingIds.GetValueOrDefault(path);
}
