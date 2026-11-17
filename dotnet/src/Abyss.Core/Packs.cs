using Abyss.Native;

namespace Abyss.Core;

/// <summary>What an entry of a pack holds.</summary>
public enum PackEntryKind : uint
{
    /// <summary>The pack holds nothing under the path.</summary>
    None = 0,

    /// <summary>An image, as its KTX2 import with the settings it was imported with.</summary>
    Image = 1,

    /// <summary>A model's meshes, as its <c>.abymesh</c> import.</summary>
    Mesh = 2,

    /// <summary>A material, as an <c>.abymat</c>.</summary>
    Material = 3,

    /// <summary>A game's shader: its layout as part 0, and each compiled variant a part after it.</summary>
    Shader = 4,

    /// <summary>A scene, as its column image; see <see cref="Scenes.SceneImage"/>.</summary>
    Scene = 5,

    /// <summary>A prefab, as the column image of its document.</summary>
    Prefab = 6,

    /// <summary>The build's settings: its name, its window and its scenes; see <see cref="BuildSettings"/>.</summary>
    Settings = 7,

    /// <summary>What the pack holds, by path and identity, and the address and labels of each addressable asset; see <see cref="AssetCatalog"/>.</summary>
    Catalog = 8,

    /// <summary>A model's skins and clips, as its <c>.abyanim</c> import; see <see cref="ModelImporter.AnimationOf"/>.</summary>
    Animation = 9,

    /// <summary>A sound clip: the settings it is played with, then its file's bytes, never compressed; see <see cref="PackWriter.AddAudio"/>.</summary>
    Audio = 10,

    /// <summary>An animator controller, as <see cref="World.PackController"/> makes it.</summary>
    Controller = 11,

    /// <summary>An image's slices, as <see cref="SpriteSheet.EngineJson"/> writes them: part 1 of the image, named its path and <c>#slices</c>.</summary>
    SpriteSheet = 12,

    /// <summary>A clip file, as <see cref="World.PackAnimationClip"/> gives it.</summary>
    AnimationClip = 13,

    /// <summary>A stylesheet, its CSS as it is: what the engine's asset server reads in place of the file.</summary>
    StyleSheet = 14,

    /// <summary>A model's description, as its import wrote it, named its path and <see cref="Pack.ModelDescriptionLabel"/>: what a built game reads one of its own materials from.</summary>
    ModelDescription = 15,

    /// <summary>A data asset declared in code: its struct's bytes and the field table they were written by, which <see cref="World.Data{T}"/> reads.</summary>
    DataAsset = 16,

    /// <summary>What a package worked out of a model's meshes as the editor imported it, named its path, <c>#Baked/</c> and the baker: what <see cref="World.Baked"/> reads.</summary>
    Baked = 17,

    /// <summary>A font a stylesheet names, its file as it is: what the engine's asset server reads in place of the file; see <see cref="FontFiles"/>.</summary>
    Font = 18,

    /// <summary>A file of a package's own kind a scene's <see cref="FileRef"/> names, as it is: what <see cref="World.ReadFile"/> reads.</summary>
    File = 19,

    /// <summary>One language's strings of every string table, packed as <see cref="StringTable.Pack"/> packs them, named <c>strings/</c> and the language's code: what a game hands its <see cref="Localization"/>.</summary>
    Strings = 20,

    /// <summary>A localized asset's file, JSON naming its default and each language's file by their paths, as <see cref="LocalizedAsset.ToJson"/> writes it with no identities.</summary>
    Localized = 21,
}

/// <summary>What writing a pack made.</summary>
/// <param name="Entries">How many entries it holds.</param>
/// <param name="Length">How many bytes they hold.</param>
/// <param name="Stored">How many bytes the pack is, its entries compressed.</param>
public sealed record PackWritten(int Entries, long Length, long Stored);

/// <summary>
/// A game's assets as a built game reads them: <c>game.abypack</c>, every asset in the engine's own
/// forms, each entry compressed with LZ4 where that makes it smaller, found by its path.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read from any thread.</b> Each read is made at the entry's place in the file, so a scene read
/// off the frame does not wait on a texture read on another thread. A world reads the rest of the
/// same file through its own copy of it, mounted with <see cref="World.MountPack"/>.
/// </para>
/// <para>
/// Written by <see cref="PackWriter"/>; the layout is the engine's, <c>abyss_core::pack</c>.
/// </para>
/// </remarks>
public sealed unsafe class Pack : IDisposable
{
    /// <summary>The name a built game's main pack has, beside its executable.</summary>
    public const string Main = "game.abypack";

    /// <summary>What a pack's file ends with.</summary>
    public const string Extension = ".abypack";

    /// <summary>
    /// What separates an archive's path from the path of a pack in it: <c>game.apk!/assets/game.abypack</c>,
    /// as Android names a library its loader reads out of an APK. A pack an archive keeps as it is,
    /// not compressed, is opened by such a path and read where it lies.
    /// </summary>
    public const string InArchive = "!/";

    /// <summary>
    /// What a model's prefab is called in a pack, after the model's path: <c>models/pyramid.gltf#Prefab</c>,
    /// beside the model's mesh, which has the path itself.
    /// </summary>
    public const string ModelPrefabLabel = "#Prefab";

    /// <summary>What a pack calls a model's skins and clips: the model's path and this, <c>models/fox.gltf#Animation</c>.</summary>
    public const string ModelAnimationLabel = "#Animation";

    /// <summary>What a pack calls a model's description: the model's path and this, <c>models/door.gltf#Description</c>.</summary>
    public const string ModelDescriptionLabel = "#Description";

    /// <summary>What a pack calls what a package baked of a model: the model's path, this and the baker, <c>models/door.gltf#Baked/abyss.physics3d</c>.</summary>
    public const string ModelBakedLabel = "#Baked/";

    private nint _handle;

    private Pack(nint handle, string path)
    {
        _handle = handle;
        Path = path;
    }

    /// <summary>Where it was opened from.</summary>
    public string Path { get; }

    /// <summary>Opens a pack and reads its table; no entry is read until it is asked for.</summary>
    /// <exception cref="AbyssException">The file cannot be read, or is not a pack this build reads.</exception>
    public static Pack Open(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        nint handle;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_open(path, &handle), nameof(AbyssFfi.abyss_pack_open));
        return new Pack(handle, path);
    }

    /// <summary>What the pack holds under a path, and how many bytes; <see cref="PackEntryKind.None"/> for nothing.</summary>
    /// <param name="name">The path, as a game asks for it: <c>scenes/level.scene</c>.</param>
    public (PackEntryKind Kind, long Length) Find(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        uint kind;
        ulong length;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_find(_handle, name, &kind, &length), nameof(AbyssFfi.abyss_pack_find));
        return ((PackEntryKind)kind, (long)length);
    }

    /// <summary>What the pack holds under a path, made whole and checked against its hash; null for nothing.</summary>
    /// <exception cref="AbyssException">The entry cannot be read, or is not what the pack says it is.</exception>
    public byte[]? Read(string name)
    {
        (PackEntryKind kind, long length) = Find(name);
        if (kind == PackEntryKind.None)
        {
            return null;
        }

        var bytes = new byte[length];
        fixed (byte* output = bytes)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_read(_handle, name, output, (ulong)length), nameof(AbyssFfi.abyss_pack_read));
        }

        return bytes;
    }

    /// <summary>Closes it.</summary>
    public void Dispose()
    {
        if (_handle != 0)
        {
            AbyssFfi.abyss_pack_destroy(_handle);
            _handle = 0;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Closes it if <see cref="Dispose"/> was never called.</summary>
    ~Pack() => Dispose();

    /// <summary>An identity as the sixteen bytes a pack keeps it in: its text's, in order.</summary>
    internal static byte[] Bytes(AssetGuid id) => Convert.FromHexString(id.ToString());
}

/// <summary>Writes a pack an entry at a time; nothing is a pack until <see cref="Finish"/>.</summary>
/// <remarks>
/// What goes in is the engine's own forms: an image's KTX2 import (<see cref="AddImage"/>), a
/// model's <c>.abymesh</c>, a material's <c>.abymat</c> (<see cref="World.PackMaterial"/>), a
/// shader's layout (<see cref="World.PackedShaderLayout"/>) and its compiled variants
/// (<see cref="AddVariant"/>), a scene's column image. Each entry is an asset's identity and a part.
/// </remarks>
public sealed unsafe class PackWriter : IDisposable
{
    private nint _handle;

    private PackWriter(nint handle) => _handle = handle;

    /// <summary>Starts a pack at <paramref name="path"/>, which it replaces, with <paramref name="id"/> as its identity.</summary>
    /// <exception cref="AbyssException">The file cannot be made.</exception>
    public static PackWriter Create(string path, AssetGuid id)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        byte[] identity = Pack.Bytes(id);
        nint handle;
        fixed (byte* bytes = identity)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_writer_create(path, bytes, &handle), nameof(AbyssFfi.abyss_pack_writer_create));
        }

        return new PackWriter(handle);
    }

    /// <summary>Adds an entry: <paramref name="bytes"/> under <paramref name="id"/> and <paramref name="part"/>, at the path <paramref name="name"/>.</summary>
    /// <param name="id">The asset's identity.</param>
    /// <param name="part">Which of its entries: 0 for its only one.</param>
    /// <param name="kind">What it holds.</param>
    /// <param name="name">Its path, as a game asks for it.</param>
    /// <param name="bytes">What it holds.</param>
    /// <param name="needs">The identities of what loading it loads first.</param>
    /// <exception cref="AbyssException">An identity and part added already, or the bytes cannot be written.</exception>
    public void Add(AssetGuid id, uint part, PackEntryKind kind, string name, ReadOnlySpan<byte> bytes, IReadOnlyList<AssetGuid>? needs = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        byte[] needed = [.. (needs ?? []).SelectMany(Pack.Bytes)];

        fixed (byte* idBytes = identity)
        fixed (byte* held = bytes)
        fixed (byte* neededBytes = needed)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_pack_writer_add(_handle, idBytes, part, (uint)kind, name, held, (ulong)bytes.Length, neededBytes, (uint)(needed.Length / 16)),
                nameof(AbyssFfi.abyss_pack_writer_add));
        }
    }

    /// <summary>Adds an image: its KTX2 import, with the settings it was imported with, which say how it is read and sampled.</summary>
    /// <exception cref="AbyssException">An identity and part added already, or the bytes cannot be written.</exception>
    public void AddImage(AssetGuid id, uint part, string name, ImportSettings settings, ReadOnlySpan<byte> ktx2)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        fixed (byte* idBytes = identity)
        fixed (byte* held = ktx2)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_pack_writer_add_image(_handle, idBytes, part, name, &settings, held, (ulong)ktx2.Length),
                nameof(AbyssFfi.abyss_pack_writer_add_image));
        }
    }

    /// <summary>
    /// Adds a sound clip: its file's own bytes, with the settings it is played with, never compressed,
    /// so a clip streamed is read from where it is in the pack.
    /// </summary>
    /// <exception cref="AbyssException">An identity added already, settings the engine does not have, or the bytes cannot be written.</exception>
    public void AddAudio(AssetGuid id, string name, AudioSettings settings, ReadOnlySpan<byte> sound)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        fixed (byte* idBytes = identity)
        fixed (byte* held = sound)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_pack_writer_add_audio(_handle, idBytes, name, &settings, held, (ulong)sound.Length),
                nameof(AbyssFfi.abyss_pack_writer_add_audio));
        }
    }

    /// <summary>Adds a compiled variant of a game's shader, as a part after the shader's layout: its switches and its SPIR-V.</summary>
    /// <exception cref="AbyssException">An identity and part added already, or the bytes cannot be written.</exception>
    public void AddVariant(AssetGuid id, uint part, string name, string switches, ReadOnlySpan<byte> spirv)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(switches);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        fixed (byte* idBytes = identity)
        fixed (byte* held = spirv)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_pack_writer_add_variant(_handle, idBytes, part, name, switches, held, (ulong)spirv.Length),
                nameof(AbyssFfi.abyss_pack_writer_add_variant));
        }
    }

    /// <summary>Writes the table, the dependencies, the names and the header: the pack is whole.</summary>
    /// <exception cref="AbyssException">It cannot be written, or it is whole already.</exception>
    public PackWritten Finish()
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        uint entries;
        ulong length;
        ulong stored;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_pack_writer_finish(_handle, &entries, &length, &stored),
            nameof(AbyssFfi.abyss_pack_writer_finish));
        return new PackWritten((int)entries, (long)length, (long)stored);
    }

    /// <summary>Lets go of the writer; a pack not made whole is left as far as it got.</summary>
    public void Dispose()
    {
        if (_handle != 0)
        {
            AbyssFfi.abyss_pack_writer_destroy(_handle);
            _handle = 0;
        }

        GC.SuppressFinalize(this);
    }

    /// <summary>Lets go of it if <see cref="Dispose"/> was never called.</summary>
    ~PackWriter() => Dispose();
}

/// <summary>A world's packs, and what it packs.</summary>
public sealed unsafe partial class World
{
    private readonly List<Pack> _packs = [];

    /// <summary>
    /// The packs mounted on this world, the first mounted first, each opened again for reading from
    /// any thread: what a scene is read from off the frame.
    /// </summary>
    public IReadOnlyList<Pack> Packs => _packs;

    /// <summary>
    /// Mounts the pack at <paramref name="path"/> over any mounted already, so every load looks in it
    /// before the world's folder — an image, a model's meshes, a material, a shader, and a scene the
    /// <see cref="Scenes.SceneLoader"/> loads — and says how many entries it holds.
    /// </summary>
    /// <remarks>
    /// What a built game does as it starts, with <see cref="Pack.Main"/> beside its executable. Every
    /// identity the pack holds is known as an index says it, and a game's shaders are drawn from their
    /// compiled variants, as there is no text in a pack to draw them from.
    /// </remarks>
    /// <exception cref="AbyssException">The file is not a pack this build reads.</exception>
    public int MountPack(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        string whole = System.IO.Path.GetFullPath(path);
        uint entries;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_mount(_handle, whole, &entries), nameof(AbyssFfi.abyss_pack_mount));
        }

        Pack opened = Pack.Open(whole);
        _packs.Add(opened);
        Catalog(opened);
        Stamped(opened);

        // The strings it holds of the game's languages, with the others', and its localized assets
        // and their files.
        if (_localization?.Strung(opened) is { Length: > 0 } strung)
        {
            _localization.Restring(strung);
        }

        Relocalize();
        return (int)entries;
    }

    /// <summary>
    /// Takes away the pack mounted from <paramref name="path"/> — the last mounted, if it was mounted
    /// twice — and its catalog with it, and says whether one was: what a game does with a pack it no
    /// longer needs, a level it has left.
    /// </summary>
    /// <remarks>
    /// What was loaded from it stays loaded; what is loaded after is looked for in the packs left, and
    /// the folder.
    /// </remarks>
    public bool UnmountPack(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        string whole = System.IO.Path.GetFullPath(path);
        uint unmounted;
        lock (_assets)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_unmount(_handle, whole, &unmounted), nameof(AbyssFfi.abyss_pack_unmount));
        }

        int at = _packs.FindLastIndex(pack => string.Equals(pack.Path, whole, StringComparison.Ordinal));
        if (at >= 0)
        {
            string[] strung = _localization?.Strung(_packs[at]) ?? [];
            _packs[at].Dispose();
            _packs.RemoveAt(at);
            _catalogs.RemoveAt(at);
            Unstamped(at);

            // Its strings gone, what the packs left hold of the same languages in their place; and
            // each localized asset in a file they hold.
            if (strung.Length > 0)
            {
                _localization!.Restring(strung);
            }

            Relocalize();
        }

        return unmounted != 0;
    }

    /// <summary>What the mounted packs hold under a path, from the last mounted that holds it: the pack, and what it holds.</summary>
    public (Pack Pack, PackEntryKind Kind)? Packed(string name)
    {
        for (int at = _packs.Count - 1; at >= 0; at--)
        {
            (PackEntryKind kind, _) = _packs[at].Find(name);
            if (kind != PackEntryKind.None)
            {
                return (_packs[at], kind);
            }
        }

        return null;
    }

    /// <summary>The <c>.abymat</c> the material file at <paramref name="path"/> packs into, every file it names by its identity.</summary>
    /// <exception cref="AbyssException">The file, or its shader, cannot be read, or names a file the index does not know.</exception>
    public byte[] PackMaterial(string path)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);

        lock (_assets)
        {
            uint needed;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_pack(_handle, path, null, 0, &needed), nameof(AbyssFfi.abyss_material_pack));
            var bytes = new byte[needed];
            fixed (byte* output = bytes)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_material_pack(_handle, path, output, needed, &needed), nameof(AbyssFfi.abyss_material_pack));
            }

            return bytes;
        }
    }

    /// <summary>What a pack holds of a game's shader as its part 0: its layout, with what each value starts as.</summary>
    /// <exception cref="AbyssException">The id names no shader.</exception>
    public byte[] PackedShaderLayout(ShaderId shader)
    {
        ThrowIfDisposed();

        lock (_assets)
        {
            uint needed;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_shader_packed_layout(_handle, shader.Value, null, 0, &needed), nameof(AbyssFfi.abyss_shader_packed_layout));
            var bytes = new byte[needed];
            fixed (byte* output = bytes)
            {
                AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_shader_packed_layout(_handle, shader.Value, output, needed, &needed), nameof(AbyssFfi.abyss_shader_packed_layout));
            }

            return bytes;
        }
    }

    /// <summary>Closes the packs this world opened for reading, as it is let go of.</summary>
    private void ClosePacks()
    {
        foreach (Pack pack in _packs)
        {
            pack.Dispose();
        }

        _packs.Clear();
        _catalogs.Clear();
    }
}
