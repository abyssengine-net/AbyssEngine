using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Abyss.Core.Scenes;

/// <summary>One node of a model: an entity of its prefab.</summary>
/// <param name="Name">What the file calls it, or <c>GltfNode3</c>, as Bevy's loader names one it does not.</param>
/// <param name="Translation">Where it is in its parent, its axes turned and its Scale Factor applied as the import's were.</param>
/// <param name="Rotation">How it is turned in its parent.</param>
/// <param name="Scale">How it is scaled in its parent.</param>
/// <param name="Mesh">The mesh it draws, by index into <see cref="ModelDescription.Meshes"/>.</param>
/// <param name="Children">Its children, by index into <see cref="ModelDescription.Nodes"/>.</param>
public sealed record ModelNode(
    string Name,
    Vector3 Translation,
    Quaternion Rotation,
    Vector3 Scale,
    int? Mesh,
    IReadOnlyList<int> Children)
{
    /// <summary>The camera it carries, where it is one and its model's cameras are imported; looking down its -Z.</summary>
    public ModelCamera? Camera { get; init; }
}

/// <summary>A camera a model's node carries, in meters.</summary>
/// <param name="FieldOfView">The angle from the foot of its view to its head, in radians, for one seen in perspective; null for one seen orthographically.</param>
/// <param name="Height">How tall an orthographic one's view is.</param>
/// <param name="Near">The nearest it draws.</param>
/// <param name="Far">The farthest it draws.</param>
public sealed record ModelCamera(float? FieldOfView, float Height, float Near, float Far);

/// <summary>One mesh of a model: a primitive or several, each drawn with a material of its own.</summary>
/// <param name="Name">What the file calls it.</param>
/// <param name="Primitives">Its primitives, in its order.</param>
public sealed record ModelMesh(string? Name, IReadOnlyList<ModelPrimitive> Primitives)
{
    /// <summary>Its blend shapes, glTF's morph targets, which every primitive of it shares, in their order; none where it has none.</summary>
    public IReadOnlyList<ModelShape> Shapes { get; init; } = [];
}

/// <summary>One blend shape of a model's mesh.</summary>
/// <param name="Name">What it is called: the file's name for it, or <c>Shape0</c> and on.</param>
/// <param name="Weight">The weight the file starts it at: 0 the mesh as it is, 1 the shape whole.</param>
public sealed record ModelShape(string Name, float Weight);

/// <summary>One primitive: a mesh of the import, and what it is drawn with.</summary>
/// <param name="Label"><c>Meshes/Frame</c>, as a scene names it after the model's path.</param>
/// <param name="Name">What Bevy's loader names the entity it spawns for it: <c>Mesh.Material</c>, or the mesh's name alone.</param>
/// <param name="Material">Its material, by index into <see cref="ModelDescription.Materials"/>, or null for the default.</param>
public sealed record ModelPrimitive(string Label, string Name, int? Material);

/// <summary>One material of a model, as Bevy's own surface says it, its textures by index.</summary>
/// <param name="Name">What the file calls it.</param>
/// <param name="Label"><c>Materials/Stone</c>, as the import labels it by its name.</param>
/// <param name="Surface">Its numbers, its texture slots empty.</param>
/// <param name="BaseColorTexture">The texture its color is multiplied by.</param>
/// <param name="MetallicRoughnessTexture">The texture its roughness and metalness are multiplied by.</param>
/// <param name="NormalTexture">Its normal map.</param>
/// <param name="OcclusionTexture">The texture whose red darkens its ambient light.</param>
/// <param name="EmissiveTexture">The texture its light is multiplied by.</param>
public sealed record ModelMaterial(
    string? Name,
    string Label,
    SceneMaterial Surface,
    int? BaseColorTexture,
    int? MetallicRoughnessTexture,
    int? NormalTexture,
    int? OcclusionTexture,
    int? EmissiveTexture);

/// <summary>One clip of a model, as its import lists it.</summary>
/// <param name="Name">What it is called - what the file calls its take, or <c>Animation0</c>, or what its import settings name it - and what a path names it by, <c>models/fox.gltf#Walk</c>.</param>
/// <param name="Duration">How long it is, in seconds.</param>
/// <param name="Loops">Whether it loops when nothing says otherwise, as its Loop setting said when it was imported.</param>
/// <param name="Channels">How many channels it has: a node's translation, rotation or scale each.</param>
/// <param name="Keys">How many keys its longest channel has.</param>
public sealed record ModelClip(string Name, float Duration, bool Loops, int Channels, int Keys)
{
    /// <summary>
    /// What its channels move, each by its path of names below the model's root, once each:
    /// <c>Dino_Center/Spine1</c> as <c>["Dino_Center", "Spine1"]</c>. Empty from an older import.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Targets { get; init; } = [];

    /// <summary>
    /// How far its root bone travels from its first frame to its last, in meters in the model's
    /// space, and how far it turns about the up axis, in radians: what its root motion would take,
    /// taken or not. Null where it moves no root bone.
    /// </summary>
    public (System.Numerics.Vector3 Travel, float Turn)? Root { get; init; }

    /// <summary>The take it is cut from, by the name the file gives it: its own name where it is a take imported whole.</summary>
    public string Take { get; init; } = string.Empty;

    /// <summary>Where in its take it starts, in seconds.</summary>
    public float From { get; init; }

    /// <summary>Where in its take it ends, in seconds.</summary>
    public float To { get; init; }
}

/// <summary>One of a model's takes - the animations its file holds - which its clips are cut from.</summary>
/// <param name="Name">What the file calls it, or <c>Animation0</c>.</param>
/// <param name="Duration">How long it is, in seconds.</param>
/// <param name="Rate">How many frames a second it was made at, as the file says, or as its keys are spaced.</param>
public sealed record ModelTake(string Name, float Duration, float Rate);

/// <summary>One skin of a model, as its import lists it.</summary>
/// <param name="Joints">How many joints it has.</param>
/// <param name="Meshes">The meshes drawn with it, by their labels: <c>Meshes/Frame</c>.</param>
public sealed record ModelSkin(int Joints, IReadOnlyList<string> Meshes);

/// <summary>One texture of a model.</summary>
/// <param name="Label"><c>Textures/Bark</c>, as the import labels it by its name.</param>
/// <param name="File">Where its image is, relative to the model, when that is a file of its own; null when the model carries it and it was imported beside the model's meshes.</param>
/// <param name="Settings">How the import read and samples one the model carries: as numbers or color, a normal map or not, its filter and wrap.</param>
/// <param name="Problem">Why one the model carries could not be imported, or null.</param>
public sealed record ModelTexture(string Label, string? File, ImportSettings Settings, string? Problem)
{
    /// <summary>
    /// The textures, by their place in <see cref="ModelDescription.Textures"/>, whose roughness and
    /// metalness maps the import packed into this one, which the model then carries: none for a
    /// texture of the file.
    /// </summary>
    public IReadOnlyList<int> PackedFrom { get; init; } = [];
}

/// <summary>
/// What an import says of a model besides its meshes - its nodes, materials and textures - read
/// from the description the engine writes beside them; see <see cref="ModelImporter.DescriptionOf"/>.
/// </summary>
/// <param name="Scene">The name of the scene the file spawns, if it gives one.</param>
/// <param name="Roots">The nodes at that scene's top, by index into <paramref name="Nodes"/>.</param>
/// <param name="Nodes">Every node of the file, in its order.</param>
/// <param name="Meshes">Every mesh of the file, in its order.</param>
/// <param name="Materials">Every material of the file, in its order.</param>
/// <param name="Textures">Every texture of the file, in its order.</param>
public sealed record ModelDescription(
    string? Scene,
    IReadOnlyList<int> Roots,
    IReadOnlyList<ModelNode> Nodes,
    IReadOnlyList<ModelMesh> Meshes,
    IReadOnlyList<ModelMaterial> Materials,
    IReadOnlyList<ModelTexture> Textures)
{
    /// <summary>Its clips, in the file's order; none for a model with none, or whose clips are left out.</summary>
    public IReadOnlyList<ModelClip> Clips { get; init; } = [];

    /// <summary>Its skins, in the file's order.</summary>
    public IReadOnlyList<ModelSkin> Skins { get; init; } = [];

    /// <summary>How many of its animations' channels moved a morph target's weights, which are not imported.</summary>
    public int MorphChannels { get; init; }

    /// <summary>
    /// Whether a primitive its file gives no material has vertex colors, which the default material it is drawn with is
    /// then multiplied by, as each of <see cref="Materials"/> says of its own in <see cref="SceneMaterial.VertexColors"/>.
    /// </summary>
    public bool DefaultVertexColors { get; init; }

    /// <summary>
    /// Each node's path of names below its prefab's root, by its place in <see cref="Nodes"/>: what a
    /// clip names it by, the root's empty. Empty from an older import.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> Paths { get; init; } = [];

    /// <summary>
    /// The bone its clips' root motion is taken from, by its path of names below the prefab's root:
    /// the one its import settings name, or its skeleton's top bone; null for a model with neither.
    /// </summary>
    public IReadOnlyList<string>? RootBone { get; init; }

    /// <summary>Its takes - the animations its file holds - which its clips are cut from, in the file's order; none from a model imported before they were written down.</summary>
    public IReadOnlyList<ModelTake> Takes { get; init; } = [];

    /// <summary>Whether its prefab has an animator: it has clips, or a skin to play another model's on.</summary>
    public bool Animated => Clips.Count > 0 || Skins.Count > 0;

    /// <summary>Reads a description the engine wrote.</summary>
    /// <param name="file">The description, its whole path.</param>
    /// <exception cref="IOException">It cannot be read.</exception>
    /// <exception cref="InvalidDataException">It is not a description this build reads.</exception>
    public static ModelDescription Read(string file) => Parse(File.ReadAllText(file));

    /// <summary>Reads a description from its text.</summary>
    /// <exception cref="InvalidDataException">It is not a description this build reads.</exception>
    public static ModelDescription Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;

            return new ModelDescription(
                Text(root.GetProperty("scene")),
                [.. root.GetProperty("roots").EnumerateArray().Select(index => index.GetInt32())],
                [.. root.GetProperty("nodes").EnumerateArray().Select(Node)],
                [.. root.GetProperty("meshes").EnumerateArray().Select(Mesh)],
                [.. root.GetProperty("materials").EnumerateArray().Select(Material)],
                [.. root.GetProperty("textures").EnumerateArray().Select(Texture)])
            {
                Clips = [.. root.GetProperty("clips").EnumerateArray().Select(clip => new ModelClip(
                        clip.GetProperty("name").GetString() ?? string.Empty,
                        clip.GetProperty("duration").GetSingle(),
                        clip.GetProperty("loop").GetBoolean(),
                        clip.GetProperty("channels").GetInt32(),
                        clip.GetProperty("keys").GetInt32())
                    {
                        Targets = PathsOf(clip.GetProperty("targets")),
                        Root = clip.TryGetProperty("rootTravel", out JsonElement travel) && travel.ValueKind == JsonValueKind.Array
                            && clip.TryGetProperty("rootTurn", out JsonElement turn) && turn.ValueKind == JsonValueKind.Number
                            ? (new System.Numerics.Vector3(travel[0].GetSingle(), travel[1].GetSingle(), travel[2].GetSingle()), turn.GetSingle())
                            : null,
                        Take = clip.GetProperty("take").GetString() is { Length: > 0 } taken ? taken : clip.GetProperty("name").GetString() ?? string.Empty,
                        From = clip.GetProperty("from").GetSingle(),
                        To = clip.GetProperty("to").GetSingle(),
                    })],
                Skins = [.. root.GetProperty("skins").EnumerateArray().Select(skin => new ModelSkin(
                    skin.GetProperty("joints").GetInt32(),
                    [.. skin.GetProperty("meshes").EnumerateArray().Select(mesh => mesh.GetString() ?? string.Empty)]))],
                MorphChannels = root.GetProperty("morphChannels").GetInt32(),
                DefaultVertexColors = root.GetProperty("defaultVertexColors").GetBoolean(),
                Paths = PathsOf(root.GetProperty("paths")),
                Takes = [.. root.GetProperty("takes").EnumerateArray().Select(take => new ModelTake(take.GetProperty("name").GetString() ?? string.Empty, take.GetProperty("duration").GetSingle(), take.GetProperty("rate").GetSingle()))],
                RootBone = root.TryGetProperty("rootBone", out JsonElement bone) && bone.ValueKind == JsonValueKind.Array
                    ? [.. bone.EnumerateArray().Select(name => name.GetString() ?? string.Empty)]
                    : null,
            };
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            throw new InvalidDataException($"the model's description could not be read: {error.Message}", error);
        }
    }

    /// <summary>Paths of names, as the description writes them: a list of lists of text.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> PathsOf(JsonElement paths) =>
        [.. paths.EnumerateArray().Select(path => (IReadOnlyList<string>)[.. path.EnumerateArray().Select(name => name.GetString() ?? string.Empty)])];

    private static ModelNode Node(JsonElement node)
    {
        JsonElement translation = node.GetProperty("translation");
        JsonElement rotation = node.GetProperty("rotation");
        JsonElement scale = node.GetProperty("scale");

        return new ModelNode(
            node.GetProperty("name").GetString() ?? string.Empty,
            new Vector3(translation[0].GetSingle(), translation[1].GetSingle(), translation[2].GetSingle()),
            new Quaternion(rotation[0].GetSingle(), rotation[1].GetSingle(), rotation[2].GetSingle(), rotation[3].GetSingle()),
            new Vector3(scale[0].GetSingle(), scale[1].GetSingle(), scale[2].GetSingle()),
            Index(node.GetProperty("mesh")),
            [.. node.GetProperty("children").EnumerateArray().Select(child => child.GetInt32())])
        {
            Camera = node.TryGetProperty("camera", out JsonElement camera) && camera.ValueKind == JsonValueKind.Object
                ? new ModelCamera(
                    camera.TryGetProperty("fov", out JsonElement fov) && fov.ValueKind == JsonValueKind.Number ? fov.GetSingle() : null,
                    camera.TryGetProperty("height", out JsonElement height) ? height.GetSingle() : 0f,
                    camera.TryGetProperty("near", out JsonElement near) ? near.GetSingle() : 0.1f,
                    camera.TryGetProperty("far", out JsonElement far) ? far.GetSingle() : 1000f)
                : null,
        };
    }

    private static ModelMesh Mesh(JsonElement mesh) => new(
        Text(mesh.GetProperty("name")),
        [.. mesh.GetProperty("primitives").EnumerateArray().Select(primitive => new ModelPrimitive(
            primitive.GetProperty("label").GetString() ?? string.Empty,
            primitive.GetProperty("name").GetString() ?? string.Empty,
            Index(primitive.GetProperty("material"))))])
    {
        Shapes = mesh.TryGetProperty("shapes", out JsonElement shapes) && shapes.ValueKind == JsonValueKind.Array
            ? [.. shapes.EnumerateArray().Select(shape => new ModelShape(
                shape.GetProperty("name").GetString() ?? string.Empty,
                shape.TryGetProperty("weight", out JsonElement weight) ? weight.GetSingle() : 0f))]
            : [],
    };

    private static ModelMaterial Material(JsonElement material)
    {
        JsonElement color = material.GetProperty("baseColor");
        JsonElement emissive = material.GetProperty("emissive");

        // Said only where the file moves its textures.
        var plain = new SceneMaterial();
        bool moved = material.TryGetProperty("tiling", out JsonElement tiling) & material.TryGetProperty("offset", out JsonElement offset);

        return new ModelMaterial(
            Text(material.GetProperty("name")),
            material.GetProperty("label").GetString() ?? string.Empty,
            new SceneMaterial
            {
                // The model's description says its colors as Bevy's material holds them: linear.
                BaseColor = Color.FromLinear(new Vector4(
                    color[0].GetSingle(),
                    color[1].GetSingle(),
                    color[2].GetSingle(),
                    color[3].GetSingle())),
                Emissive = Color.FromLinear(new Vector4(
                    emissive[0].GetSingle(),
                    emissive[1].GetSingle(),
                    emissive[2].GetSingle(),
                    1f)),
                Metallic = material.GetProperty("metallic").GetSingle(),
                Roughness = material.GetProperty("roughness").GetSingle(),
                AlphaCutoff = material.GetProperty("alphaCutoff").GetSingle(),
                TilingX = moved ? tiling[0].GetSingle() : plain.TilingX,
                TilingY = moved ? tiling[1].GetSingle() : plain.TilingY,
                OffsetX = moved ? offset[0].GetSingle() : plain.OffsetX,
                OffsetY = moved ? offset[1].GetSingle() : plain.OffsetY,
                Unlit = material.GetProperty("unlit").GetBoolean(),
                DoubleSided = material.GetProperty("doubleSided").GetBoolean(),
                VertexColors = material.GetProperty("vertexColors").GetBoolean(),
                AlphaMode = material.GetProperty("alpha").GetString() switch
                {
                    "mask" => AlphaMode.Mask,
                    "blend" => AlphaMode.Blend,
                    _ => AlphaMode.Opaque,
                },

                // Said only where the file lays a texture by its second set of texture coordinates.
                Uv1Textures = material.TryGetProperty("uv1Textures", out JsonElement uv1) ? (StandardTextures)uv1.GetUInt32() : StandardTextures.None,
            },
            Index(material.GetProperty("baseColorTexture")),
            Index(material.GetProperty("metallicRoughnessTexture")),
            Index(material.GetProperty("normalTexture")),
            Index(material.GetProperty("occlusionTexture")),
            Index(material.GetProperty("emissiveTexture")));
    }

    private static ModelTexture Texture(JsonElement texture) => new(
        texture.GetProperty("label").GetString() ?? string.Empty,
        Text(texture.GetProperty("file")),
        ImportSettings.NothingSaid with
        {
            Color = (ImportColor)texture.GetProperty("color").GetUInt32(),
            Filter = (ImportFilter)texture.GetProperty("filter").GetUInt32(),
            Wrap = (ImportWrap)texture.GetProperty("wrap").GetUInt32(),
            WrapV = (ImportWrap)texture.GetProperty("wrapV").GetUInt32(),
            TextureType = (ImportTextureType)texture.GetProperty("textureType").GetUInt32(),
        },
        Text(texture.GetProperty("problem")))
    {
        PackedFrom = texture.TryGetProperty("packedFrom", out JsonElement from) && from.ValueKind == JsonValueKind.Array
            ? [.. from.EnumerateArray().Select(index => index.GetInt32())]
            : [],
    };

    private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetString();

    private static int? Index(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetInt32();
}

/// <summary>
/// A model's prefab: what an import says of its nodes, materials and textures, made into a prefab
/// document that the editor keeps beside the import (<see cref="ModelImporter.PrefabOf"/>) and
/// <see cref="PrefabFolder"/> reads when a scene instances the model.
/// </summary>
/// <remarks>
/// <para>
/// Each node is an entity with the node's transform. A mesh of one primitive is drawn by its node; one
/// of several gets a child per primitive, named as Bevy's loader names them, since an entity draws one
/// mesh with one material. The root is named after the file: a file's single top node is the root,
/// with its transform, and a file with several, or set to Preserve Hierarchy, gets its own root above
/// them.
/// </para>
/// <para>
/// An entity's id is the model's identity plus the path of node names to it, a second sibling with the
/// same name told apart by being second. So a reimport (another Scale Factor, a moved node) keeps each
/// node's id and the scene's changes to an instance; the Preserve Hierarchy root is not in the path,
/// so toggling it keeps them too. A node renamed in the file counts as removed.
/// </para>
/// <para>
/// Its materials are written in as the values Bevy's loader makes of the file's, their textures naming
/// the images the import made (the model's identity and <c>#Textures/Bark</c>) or the project file beside
/// the model.
/// </para>
/// </remarks>
public static class ModelPrefab
{
    /// <summary>
    /// What <see cref="Build(ModelDescription, string, AssetGuid, bool, Func{string, AssetGuid}, List{string}, Func{string, RemappedMaterial?}?, bool, bool)"/> is: a prefab made by any other is made again.
    /// </summary>
    /// <remarks>Raised whenever what it makes of the same description changes.</remarks>
    public const uint Version = 1;

    /// <summary>Bevy's marker of a mesh that casts no shadow, which Cast Shadows off puts on each of a model's meshes.</summary>
    public const string NoShadowCast = "NotShadowCaster";

    /// <summary>Bevy's marker of a mesh no shadow falls on, which Receive Shadows off puts on each of a model's meshes.</summary>
    public const string NoShadowReceived = "NotShadowReceiver";

    /// <summary>The name of the material a primitive the file gives none is drawn with, as Bevy's loader labels it.</summary>
    private const string DefaultMaterial = "DefaultMaterial";

    /// <summary>What plays a model's clips: the engine's component, on the prefab's root.</summary>
    public const string Animator = "Animator";

    /// <summary>Makes a model's prefab.</summary>
    /// <param name="model">What its import says of it.</param>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="id">The model's identity, which its meshes and the images it carries are named by.</param>
    /// <param name="keepHierarchy">Whether the prefab keeps a root of its own above a file's one node at the top.</param>
    /// <param name="identify">The identity of a file under the asset root, by its path there; for an image beside the model.</param>
    /// <param name="notes">What could not be made, in words.</param>
    public static SceneDocument Build(
        ModelDescription model,
        string path,
        AssetGuid id,
        bool keepHierarchy,
        Func<string, AssetGuid> identify,
        List<string> notes) =>
        Build(model, path, id, keepHierarchy, identify, notes, remapped: null);

    /// <summary>Makes a model's prefab, each of its materials given a file drawn as that file.</summary>
    /// <param name="model">What its import says of it.</param>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="id">The model's identity, which its meshes and the images it carries are named by.</param>
    /// <param name="keepHierarchy">Whether the prefab keeps a root of its own above a file's one node at the top.</param>
    /// <param name="identify">The identity of a file under the asset root, by its path there; for an image beside the model.</param>
    /// <param name="notes">What could not be made, in words.</param>
    /// <param name="remapped">
    /// The material file a material is drawn as, by its name (<see cref="NameOf"/>), with where it is
    /// now; null for the model's own. See <see cref="MaterialRemap"/>.
    /// </param>
    /// <param name="castShadows">Whether its meshes cast shadows: Cast Shadows. Off, each carries <see cref="NoShadowCast"/>.</param>
    /// <param name="receiveShadows">Whether shadows fall on its meshes: Receive Shadows. Off, each carries <see cref="NoShadowReceived"/>.</param>
    public static SceneDocument Build(
        ModelDescription model,
        string path,
        AssetGuid id,
        bool keepHierarchy,
        Func<string, AssetGuid> identify,
        List<string> notes,
        Func<string, RemappedMaterial?>? remapped,
        bool castShadows = true,
        bool receiveShadows = true)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(identify);
        ArgumentNullException.ThrowIfNull(notes);

        var building = new Building(model, path, id, identify, notes, remapped: remapped) { CastShadows = castShadows, ReceiveShadows = receiveShadows };
        string name = Path.GetFileNameWithoutExtension(path);

        if (!keepHierarchy && model.Roots.Count == 1)
        {
            building.Node(model.Roots[0], null, model.Nodes[model.Roots[0]].Name, name);
        }
        else
        {
            int root = building.Entity(name, null, building.IdOf(string.Empty), Vector3.Zero, Quaternion.Identity, Vector3.One);
            foreach (int node in model.Roots)
            {
                building.Node(node, root, model.Nodes[node].Name, null);
            }
        }

        // What plays its clips, or another file's on its skin, on what is under it, by their names.
        if (model.Animated)
        {
            building.Animate(0);
        }

        return building.Document;
    }

    /// <summary>
    /// One of a model's materials as a material of <paramref name="document"/>'s own: its surface, and each
    /// image it draws with (one the model carries, <c>models/x.gltf#Textures/Bark</c>, or the file beside it)
    /// added to the document's assets. Null for a label the model has no material by.
    /// </summary>
    /// <remarks>
    /// What a scene naming <c>models/x.gltf#Materials/Stone</c> is packed with, as a built game has no glTF to
    /// read it from; the same material the model's prefab draws with.
    /// </remarks>
    /// <param name="model">What its import says of it.</param>
    /// <param name="path">The model, by its path under the asset root.</param>
    /// <param name="id">The model's identity, which the images it carries are named by.</param>
    /// <param name="label">The material, as a path names it: <c>Materials/Stone</c>.</param>
    /// <param name="identify">The identity of a file under the asset root, by its path there.</param>
    /// <param name="document">The document the images go into.</param>
    /// <param name="notes">What could not be made, in words.</param>
    public static SceneMaterial? Surface(
        ModelDescription model,
        string path,
        AssetGuid id,
        string label,
        Func<string, AssetGuid> identify,
        SceneDocument document,
        List<string> notes)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(identify);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(notes);

        int index = model.Materials.ToList().FindIndex(material => material.Label == label);
        return index < 0 ? null : new Building(model, path, id, identify, notes, document).SurfaceOf(model.Materials[index]);
    }

    /// <summary>
    /// What a model's material is known by to what is given in its place
    /// (<see cref="MaterialRemap"/>): its name in the file, or its label's, <c>Material0</c> of
    /// <c>Materials/Material0</c>, for one the file names nothing.
    /// </summary>
    public static string NameOf(ModelMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return ModelLabels.MaterialName(material.Name, material.Label);
    }

    /// <summary>
    /// A file a model names relative to itself - a texture's image in a file of its own - by its path
    /// under the asset root, or null for one outside it.
    /// </summary>
    /// <param name="model">The model, by its path under the asset root.</param>
    /// <param name="file">The file, as the model's import names it, relative to the model.</param>
    public static string? BesideOf(string model, string file)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(file);

        string folder = Path.GetDirectoryName(model.Replace('\\', '/')) ?? string.Empty;
        var parts = new List<string>();

        foreach (string part in $"{folder}/{file}".Replace('\\', '/').Split('/'))
        {
            switch (part)
            {
                case "" or ".":
                    break;
                case "..":
                    if (parts.Count == 0)
                    {
                        return null;
                    }

                    parts.RemoveAt(parts.Count - 1);
                    break;
                default:
                    parts.Add(part);
                    break;
            }
        }

        return parts.Count == 0 ? null : string.Join('/', parts);
    }

    /// <summary>One prefab being made, and what it has made so far.</summary>
    private sealed class Building(
        ModelDescription model,
        string path,
        AssetGuid id,
        Func<string, AssetGuid> identify,
        List<string> notes,
        SceneDocument? document = null,
        Func<string, RemappedMaterial?>? remapped = null)
    {
        private readonly Dictionary<int, string> _materials = [];
        private readonly Dictionary<int, string?> _images = [];
        private readonly HashSet<ulong> _ids = [];
        private string? _default;

        /// <summary>Whether the meshes it draws cast shadows.</summary>
        public bool CastShadows { get; init; } = true;

        /// <summary>Whether shadows fall on the meshes it draws.</summary>
        public bool ReceiveShadows { get; init; } = true;

        public SceneDocument Document { get; } = document ?? new();

        /// <summary>Makes a node's entity and everything below it.</summary>
        /// <param name="index">The node.</param>
        /// <param name="parent">The entity it hangs from, or null for the root.</param>
        /// <param name="named">The path of names to it.</param>
        /// <param name="rename">The name the entity is given rather than the node's: the file's, for the root.</param>
        public void Node(int index, int? parent, string named, string? rename)
        {
            ModelNode node = model.Nodes[index];
            int at = Entity(rename ?? node.Name, parent, IdOf(named), node.Translation, node.Rotation, node.Scale);
            if (node.Camera is { } camera)
            {
                Lens(at, camera);
            }

            if (node.Mesh is int mesh && mesh >= 0 && mesh < model.Meshes.Count)
            {
                IReadOnlyList<ModelPrimitive> primitives = model.Meshes[mesh].Primitives;
                if (model.Meshes[mesh].Shapes.Count > 0)
                {
                    Shapes(at, model.Meshes[mesh].Shapes);
                }

                if (primitives.Count == 1)
                {
                    Draw(at, primitives[0]);
                }
                else
                {
                    foreach (ModelPrimitive primitive in primitives)
                    {
                        Draw(Entity(primitive.Name, at, IdOf($"{named}/{primitive.Name}"), Vector3.Zero, Quaternion.Identity, Vector3.One), primitive);
                    }
                }
            }

            foreach (int child in node.Children)
            {
                Node(child, at, $"{named}/{model.Nodes[child].Name}", null);
            }
        }

        /// <summary>Adds an entity, placed in its parent, and gives where it is in the document.</summary>
        public int Entity(string name, int? parent, ulong entity, Vector3 translation, Quaternion rotation, Vector3 scale)
        {
            Document.Entities.Add(new SceneEntity
            {
                Id = entity,
                Name = name,
                Parent = parent,
                Components =
                [
                    new SceneComponent
                    {
                        Name = "Transform",
                        Fields =
                        [
                            new SceneField("translation.x", [translation.X]),
                            new SceneField("translation.y", [translation.Y]),
                            new SceneField("translation.z", [translation.Z]),
                            new SceneField("rotation.x", [rotation.X]),
                            new SceneField("rotation.y", [rotation.Y]),
                            new SceneField("rotation.z", [rotation.Z]),
                            new SceneField("rotation.w", [rotation.W]),
                            new SceneField("scale.x", [scale.X]),
                            new SceneField("scale.y", [scale.Y]),
                            new SceneField("scale.z", [scale.Z]),
                        ],
                    },

                    // Seen as what it is under is, as Bevy's glTF loader spawns every node
                    // (bevy_gltf 0.20.1, src/loader/mod.rs:1550): a node drawn under one with no visibility is
                    // one Bevy warns of, and propagates nothing to.
                    new SceneComponent { Name = "Visibility", Fields = [new SceneField(string.Empty, [], "\"Inherited\"")] },
                ],
            });

            return Document.Entities.Count - 1;
        }

        /// <summary>
        /// The id of the entity a path of names leads to: the model's identity and the path, hashed to the
        /// 48 bits a document id has; one already given (a second sibling of one name, or a collision) is
        /// hashed again with a count until it is free.
        /// </summary>
        public ulong IdOf(string named)
        {
            for (int again = 0; ; again++)
            {
                string said = again == 0 ? $"{id}\n{named}" : $"{id}\n{named}\n{again}";
                byte[] hash = Digests.Sha256(Encoding.UTF8.GetBytes(said));
                ulong found = BitConverter.ToUInt64(hash, 0) & ((1UL << 48) - 1);

                if (found != 0 && _ids.Add(found))
                {
                    return found;
                }
            }
        }

        /// <summary>Gives an entity an animator, as it starts: Bevy's player and what it moves are the engine's to add.</summary>
        public void Animate(int at)
        {
            SceneEntity entity = Document.Entities[at];
            Document.Entities[at] = new SceneEntity
            {
                Id = entity.Id,
                Name = entity.Name,
                Parent = entity.Parent,
                Components = [.. entity.Components, new SceneComponent { Name = Animator, Fields = [] }],
                Mesh = entity.Mesh,
                Material = entity.Material,
            };
        }

        /// <summary>
        /// Gives a node whose mesh has blend shapes the engine's list of their weights, each as the
        /// file starts it: what its parts are drawn with, and what a scene and a script set.
        /// </summary>
        private void Shapes(int at, IReadOnlyList<ModelShape> shapes)
        {
            var fields = new List<SceneField> { new("Count", [shapes.Count]) };
            for (int place = 0; place < shapes.Count; place++)
            {
                if (shapes[place].Weight != 0f)
                {
                    fields.Add(new SceneField($"[{place}].Weight", [shapes[place].Weight]));
                }
            }

            SceneEntity entity = Document.Entities[at];
            Document.Entities[at] = new SceneEntity
            {
                Id = entity.Id,
                Name = entity.Name,
                Parent = entity.Parent,
                Components = [.. entity.Components, new SceneComponent { Name = BlendShapes.List, Fields = fields }],
                Mesh = entity.Mesh,
                Material = entity.Material,
            };
        }

        /// <summary>
        /// Gives an entity a model's camera: Bevy's 3D camera with the file's projection, switched off, so an
        /// instance neither takes the view from the scene's camera nor draws behind it.
        /// </summary>
        /// <remarks>
        /// Clip distances Bevy's projection starts at are left out, as a scene leaves them out, so an instance
        /// no one changed is no override.
        /// </remarks>
        private void Lens(int at, ModelCamera camera)
        {
            static string Number(float value) => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

            // Bevy's perspective starts 0.1 from the camera, its 3D orthographic at the camera; both end at 1000.
            string Clipped(float near)
            {
                var said = new List<string>();

                if (camera.Near != near)
                {
                    said.Add("\"near\":" + Number(camera.Near));
                }

                if (camera.Far != 1000f)
                {
                    said.Add("\"far\":" + Number(camera.Far));
                }

                return string.Concat(said.Select(part => "," + part));
            }

            string projection = camera.FieldOfView is { } fov
                ? "{\"Perspective\":{\"fov\":" + Number(fov) + Clipped(0.1f) + "}}"
                : "{\"Orthographic\":{\"scaling_mode\":{\"FixedVertical\":{\"viewport_height\":" + Number(camera.Height) + "}}" + Clipped(0f) + "}}";
            Add(at,
            [
                new SceneComponent { Name = "Camera3d", Fields = [] },
                new SceneComponent { Name = "Camera", Fields = [new SceneField("is_active", [0])] },
                new SceneComponent { Name = "Projection", Fields = [new SceneField(string.Empty, [], projection)] },
            ]);
        }

        /// <summary>Adds components to an entity of the document.</summary>
        private void Add(int at, IReadOnlyList<SceneComponent> components)
        {
            SceneEntity entity = Document.Entities[at];
            Document.Entities[at] = new SceneEntity
            {
                Id = entity.Id,
                Name = entity.Name,
                Parent = entity.Parent,
                Components = [.. entity.Components, .. components],
                Mesh = entity.Mesh,
                Material = entity.Material,
            };
        }

        /// <summary>Has an entity draw a primitive with its material.</summary>
        private void Draw(int at, ModelPrimitive primitive)
        {
            string mesh = primitive.Label;
            if (!Document.Assets.Exists(asset => asset.Name == mesh))
            {
                Document.Assets.Add(new SceneAsset
                {
                    Name = mesh,
                    Kind = SceneAssetKind.Mesh,
                    Path = $"{path}#{mesh}",
                    Guid = id,
                });
            }

            SceneEntity entity = Document.Entities[at];
            Document.Entities[at] = new SceneEntity
            {
                Id = entity.Id,
                Name = entity.Name,
                Parent = entity.Parent,
                Components = entity.Components,
                Mesh = mesh,
                Material = primitive.Material is int material && material >= 0 && material < model.Materials.Count
                    ? Material(material)
                    : Default(),
            };

            var markers = new List<SceneComponent>();
            if (!CastShadows)
            {
                markers.Add(new SceneComponent { Name = NoShadowCast, Fields = [] });
            }

            if (!ReceiveShadows)
            {
                markers.Add(new SceneComponent { Name = NoShadowReceived, Fields = [] });
            }

            if (markers.Count > 0)
            {
                Add(at, markers);
            }
        }

        /// <summary>The key of one of the model's materials, written into the document the first time.</summary>
        private string Material(int index)
        {
            if (_materials.TryGetValue(index, out string? known))
            {
                return known;
            }

            ModelMaterial material = model.Materials[index];
            string key = Unique(NameOf(material));

            // A material file given in its place is named as a scene names one, by its path and
            // identity, and none of the model's own images is written for it.
            Document.Assets.Add(remapped?.Invoke(NameOf(material)) is { } file
                ? new SceneAsset { Name = key, Kind = SceneAssetKind.Material, Path = file.Path, Guid = file.Guid }
                : new SceneAsset { Name = key, Kind = SceneAssetKind.Material, Material = SurfaceOf(material) });

            _materials[index] = key;
            return key;
        }

        /// <summary>A material's surface, its images written into the document the first time each is met.</summary>
        public SceneMaterial SurfaceOf(ModelMaterial material) =>
            material.Surface with
            {
                Texture = Image(material.BaseColorTexture),
                MetallicRoughnessTexture = Image(material.MetallicRoughnessTexture),
                NormalMapTexture = Image(material.NormalTexture),
                OcclusionTexture = Image(material.OcclusionTexture),
                EmissiveTexture = Image(material.EmissiveTexture),
            };

        /// <summary>The key of the material a primitive the file gives none is drawn with: Bevy's own default surface.</summary>
        private string Default()
        {
            if (_default is not null)
            {
                return _default;
            }

            _default = Unique(DefaultMaterial);
            Document.Assets.Add(new SceneAsset
            {
                Name = _default,
                Kind = SceneAssetKind.Material,
                Material = new SceneMaterial { VertexColors = model.DefaultVertexColors },
            });

            return _default;
        }

        /// <summary>
        /// The key of one of the model's textures, written into the document the first time: the
        /// image the import made of one the model carries, or the project's file beside it; null,
        /// with a note, for one there is none of.
        /// </summary>
        private string? Image(int? index)
        {
            if (index is not int at || at < 0 || at >= model.Textures.Count)
            {
                return null;
            }

            if (_images.TryGetValue(at, out string? known))
            {
                return known;
            }

            ModelTexture texture = model.Textures[at];
            string? key = null;

            if (texture.File is null)
            {
                if (texture.Problem is null)
                {
                    key = Unique(texture.Label);
                    Document.Assets.Add(new SceneAsset
                    {
                        Name = key,
                        Kind = SceneAssetKind.Image,
                        Path = $"{path}#{texture.Label}",
                        Guid = id,
                    });
                }
            }
            else if (Beside(texture.File) is string file)
            {
                key = Unique(texture.Label);
                Document.Assets.Add(new SceneAsset
                {
                    Name = key,
                    Kind = SceneAssetKind.Image,
                    Path = file,
                    Guid = identify(file),
                });
            }
            else
            {
                notes.Add($"'{path}' names the image '{texture.File}', which is not under the asset root, so it is drawn without it");
            }

            _images[at] = key;
            return key;
        }

        /// <summary>A file the model names relative to itself, by its path under the asset root, or null for one outside it.</summary>
        private string? Beside(string file) => BesideOf(path, file);

        /// <summary>A key no asset in the document has yet.</summary>
        private string Unique(string wanted)
        {
            string key = wanted;
            for (int suffix = 2; Document.Assets.Exists(asset => asset.Name == key); suffix++)
            {
                key = $"{wanted} {suffix}";
            }

            return key;
        }
    }
}
