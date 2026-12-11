namespace Abyss.Core;

/// <summary>
/// An addressable asset as the build names it in a game's code (<c>Addresses.Scenes.Moons</c>): its
/// address and identity, typed by asset kind, so passing a clip where a prefab goes is a build error,
/// and so is using a key whose asset was removed.
/// </summary>
/// <remarks>
/// <para>
/// The build writes a key for each addressable file and each clip of an addressable model, from the
/// assets' sidecars (see <see cref="AddressCodeNames"/> for naming). A key is resolved by identity
/// first, wherever the file is now, then by address, so a file moved or readdressed without
/// rebuilding the game's code is still found.
/// </para>
/// <para>
/// It is not a string, and has no conversion to one, which would let a key pass where any address is
/// accepted; <see cref="Address"/> and <see cref="ToString"/> give the address. A game's code loads
/// assets only by key: loading by string is a build error (ABYSS026).
/// </para>
/// <para>
/// To store a reference to an asset (the hat a player bought), save its key's <see cref="Id"/>, and
/// make a key of its kind from it again: <c>PrefabAddress.FromId(id)</c>. The identity belongs to the
/// file permanently, wherever it moves and however it is renamed.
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
/// The key of a part of a model's mesh - what is drawn with one of its materials - on the model's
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
public class ImageAddress : AssetKey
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

/// <summary>
/// The key of a slice of an image cut into sprites, which <see cref="World.SetSpriteImage(ulong, SliceAddress)"/>
/// takes: its image's key, and the slice's name. A sliced image's own key, which the build writes, has
/// its slices on it: <c>Addresses.Hero.Slices.Run0</c>.
/// </summary>
public sealed class SliceAddress : AssetKey
{
    /// <summary>A key for the slice called <paramref name="slice"/> of the image at <paramref name="address"/>.</summary>
    /// <param name="address">What its image is loaded by: <c>sprites/hero</c>, <c>sprites/hero#Sheet</c>.</param>
    /// <param name="slice">What the slice is called: <c>Run0</c>.</param>
    /// <param name="id">The identity of its image's file, as its sidecar writes it; null for none.</param>
    public SliceAddress(string address, string slice, string? id = null)
        : base(address, id)
    {
        ArgumentException.ThrowIfNullOrEmpty(slice);
        Slice = slice;
    }

    /// <summary>What the slice is called.</summary>
    public string Slice { get; }

    /// <summary>Its image's key.</summary>
    public ImageAddress Image => new(Address, Id.Known ? Id.ToString() : null);

    /// <inheritdoc/>
    public override string ToString() => $"{Address}, {Slice}";
}

/// <summary>
/// A data asset's key, typed by its kind, which <see cref="World.Data{T}(DataAddress{T})"/> reads: a
/// <c>.asset</c> file's, or one an importer made of a file's, <c>Addresses.Items.Data.Sword</c>.
/// </summary>
/// <typeparam name="T">The kind of data asset, a struct marked <see cref="DataAssetAttribute"/>.</typeparam>
public class DataAddress<T> : AssetKey
    where T : unmanaged
{
    // The asset's own identity, boxed so a system on another thread reads all of it or none.
    private object? _asset;

    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public DataAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the data asset of the identity <paramref name="id"/>, a file's or one an importer made: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static DataAddress<T> FromId(AssetGuid id) => new(Identified(id), id.ToString());

    /// <summary>
    /// The identity of the data asset itself: its file's, or, for one an importer made, the part's of
    /// its label (<see cref="AssetGuid.OfPart"/>); none for a key found by its address alone.
    /// </summary>
    internal AssetGuid Asset
    {
        get
        {
            if (_asset is AssetGuid kept)
            {
                return kept;
            }

            if (!Id.Known)
            {
                return AssetGuid.None;
            }

            AssetGuid asset = AssetDatabase.Label(Address) is { } label ? AssetGuid.OfPart(Id, label) : Id;
            _asset = asset;
            return asset;
        }
    }
}

/// <summary>
/// A font's key, which <see cref="UiElement.SetFont(FontAddress)"/> takes: a <c>.ttf</c>'s or an
/// <c>.otf</c>'s, or the file's an importer made a font of, a bitmap font's <c>.fnt</c>.
/// </summary>
public class FontAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public FontAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static FontAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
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

/// <summary>
/// A video's key, which <see cref="WorldVideos.Play(ulong, VideoAddress)"/> plays on a Video Player. A video's own key,
/// which the build writes, has its sound tracks on it: <c>Addresses.Cutscenes.Intro.Tracks.Music</c>.
/// </summary>
public class VideoAddress : AssetKey
{
    /// <inheritdoc cref="AssetKey(string, string?)"/>
    public VideoAddress(string address, string? id = null)
        : base(address, id)
    {
    }

    /// <summary>The key of the file of the identity <paramref name="id"/>: one saved, made again.</summary>
    /// <exception cref="ArgumentException">The identity is none.</exception>
    public static VideoAddress FromId(AssetGuid id) => new(Identified(id), id.ToString());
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
/// A shader's key - every one of a game's shaders, and of its packages', has one, as each is packed -
/// which <see cref="AssetAccess.LoadShader(ShaderAddress)"/> takes: <c>Shaders.Glow</c>, by its path
/// in the shaders folder, a package's after its id. A shader that takes values or textures has a key of
/// its own type, which carries a key for each: <c>Shaders.Glow.Speed</c>, a <see cref="ShaderParameter{T}"/>.
/// </summary>
public class ShaderAddress : AssetKey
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
/// A label addressable assets carry, as the build names it in a game's code - <c>Labels.Animals</c> -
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
