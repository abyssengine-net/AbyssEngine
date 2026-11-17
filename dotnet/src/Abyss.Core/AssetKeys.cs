namespace Abyss.Core;

/// <summary>
/// An addressable asset as the build names it in a game's code — <c>Addresses.Scenes.Moons</c> —
/// its address and its identity: of one kind of asset each, so a clip given where a prefab goes is a
/// build error, and a key whose asset went is one where it is used.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written by the build</b> from the assets' sidecars, a key for each addressable file and each clip
/// of an addressable model; see <see cref="AddressCodeNames"/> for how each is named.
/// </para>
/// <para>
/// <b>Found by its identity first</b>, wherever the file is now, then by its address: a file moved,
/// or its address changed, while the game's code was not built again, is still found.
/// </para>
/// <para>
/// <b>Not a string.</b> No conversion to one is given, since it would let a key pass where any address
/// is taken; <see cref="Address"/> says it, as <see cref="ToString"/> does. A game's code loads assets
/// by keys alone: a string load is a build error (ABYSS026).
/// </para>
/// <para>
/// <b>Kept as its identity.</b> What a game saves of an asset — the hat a player bought — is its key's
/// <see cref="Id"/>, which a key of its kind is made from again: <c>PrefabAddress.FromId(id)</c>. It is
/// the file's for good, wherever the file moves and whatever it is renamed.
/// </para>
/// </remarks>
public abstract class AssetKey
{
    /// <summary>A key for the asset at <paramref name="address"/>, of the identity <paramref name="id"/>.</summary>
    /// <param name="address">What it is loaded by: <c>scenes/moons.scene</c>, <c>fox#Walk</c>.</param>
    /// <param name="id">Its identity, as its sidecar writes it; null for none, when it is found by its address alone.</param>
    protected AssetKey(string address, string? id)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        Address = address;
        Id = AssetGuid.Parse(id);
    }

    /// <summary>What it is loaded by, a piece of a file after <c>#</c> included.</summary>
    public string Address { get; }

    /// <summary>The identity of its file; <see cref="AssetGuid.None"/> for a key found by its address alone.</summary>
    public AssetGuid Id { get; }

    /// <inheritdoc/>
    public override string ToString() => Address;

    /// <summary>What a key made from an identity alone is loaded by: the identity itself, which no file has as its address.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    protected static string Identified(AssetGuid id)
    {
        if (!id.Known)
        {
            throw new ArgumentException("A key is made from an identity a file has, and this is none.", nameof(id));
        }

        return id.ToString();
    }
}

/// <summary>A prefab's or a model's key, which <see cref="AssetAccess.LoadPrefab(PrefabAddress)"/> takes. A model's own key, which the build writes, has its clips on it: <c>Addresses.Fox.Walk</c>.</summary>
public class PrefabAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public PrefabAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static PrefabAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>A clip's key, a model's or a clip file's, which <see cref="AssetAccess.LoadClip(ClipAddress)"/> takes.</summary>
public sealed class ClipAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public ClipAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>
    /// The key of the clip of the identity <paramref name="id"/>: a clip file's, or, with
    /// <paramref name="clip"/>, a model's clip of that name, one saved, made again.
    /// </summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static ClipAddress FromId(AssetGuid id, string? clip = null) =>
        new(clip is null ? Identified(id) : $"{Identified(id)}#{clip}", id.ToString());
}

/// <summary>
/// The key of a part of a model's mesh — what is drawn with one of its materials — on the model's
/// key, <c>Addresses.Models.Door.Meshes.Frame</c>, which <see cref="AssetAccess.LoadMesh(MeshAddress)"/> takes.
/// </summary>
public sealed class MeshAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public MeshAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the part <paramref name="label"/>, <c>Mesh0/Primitive0</c>, of the model of the identity <paramref name="id"/>, one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none, or the label is empty.</exception>
    public static MeshAddress FromId(AssetGuid id, string label)
    {
        ArgumentException.ThrowIfNullOrEmpty(label);
        return new($"{Identified(id)}#{label}", id.ToString());
    }
}

/// <summary>A material's key, which <see cref="AssetAccess.LoadMaterial(MaterialAddress)"/> takes.</summary>
public sealed class MaterialAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public MaterialAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static MaterialAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>An image's key, which <see cref="AssetAccess.LoadImage(ImageAddress)"/> takes.</summary>
public sealed class ImageAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public ImageAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static ImageAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>A sound's key, which <see cref="AssetAccess.LoadAudioClip(AudioAddress)"/> takes.</summary>
public sealed class AudioAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public AudioAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static AudioAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>A scene's key, which <see cref="SceneAccess.Load(SceneAddress, SceneMode, bool, ScenePace)"/> takes.</summary>
public sealed class SceneAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public SceneAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static SceneAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>
/// A shader's key — every one of a game's shaders, and of its packages', has one, as each is packed —
/// which <see cref="AssetAccess.LoadShader(ShaderAddress)"/> takes: <c>Shaders.Glow</c>, by its path
/// in the shaders folder, a package's after its id.
/// </summary>
public sealed class ShaderAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public ShaderAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the shader of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static ShaderAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
}

/// <summary>
/// A label addressable assets carry, as the build names it in a game's code — <c>Labels.Animals</c> —
/// which <see cref="AssetAccess.LoadPrefabs(LabelName)"/> takes: a label no asset carries any more is a
/// build error where it is used.
/// </summary>
public sealed class LabelName
{
    /// <summary>The label <paramref name="name"/>.</summary>
    /// <param name="name">The label, matched exactly.</param>
    public LabelName(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
    }

    /// <summary>The label, as its assets carry it.</summary>
    public string Name { get; }

    /// <inheritdoc/>
    public override string ToString() => Name;
}
