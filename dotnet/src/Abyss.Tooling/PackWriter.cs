using Abyss.Core;
using Abyss.Native;

namespace Abyss.Tooling;

/// <summary>What writing a pack made.</summary>
/// <param name="Entries">How many entries it holds.</param>
/// <param name="Length">How many bytes they hold.</param>
/// <param name="Stored">How many bytes the pack is, its entries compressed.</param>
public sealed record PackWritten(int Entries, long Length, long Stored);

/// <summary>How a pack's entries are compressed, each kept as it is where that is smaller.</summary>
public enum PackCodec : uint
{
    /// <summary>Nothing compressed.</summary>
    None = 0,

    /// <summary>LZ4: read at more than a gigabyte a second, even on a phone.</summary>
    Lz4 = 1,

    /// <summary>Zstd at level 19: about half what LZ4 keeps, read about a tenth as fast.</summary>
    Zstd = 2,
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

    /// <summary>Starts a pack at <paramref name="path"/>, which it replaces, its entries compressed with <paramref name="codec"/>.</summary>
    /// <exception cref="AbyssException">The file cannot be made, or the codec is none a pack is written with.</exception>
    public static PackWriter Create(string path, PackCodec codec = PackCodec.Lz4)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);

        nint handle;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_writer_create(path, (uint)codec, &handle));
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
                AbyssFfi.abyss_pack_writer_add(_handle, idBytes, part, (uint)kind, name, held, (ulong)bytes.Length, neededBytes, (uint)(needed.Length / 16)));
        }
    }

    /// <summary>
    /// Adds the file at <paramref name="path"/> as it is, never compressed, copied a piece at a time so a file of any size is
    /// never held whole: a video, which its decoder reads from where it is in the pack.
    /// </summary>
    /// <param name="id">The asset's identity.</param>
    /// <param name="part">Which of its entries: 0 for its only one.</param>
    /// <param name="kind">What it holds.</param>
    /// <param name="name">Its path, as a game asks for it.</param>
    /// <param name="path">The file's whole path.</param>
    /// <exception cref="AbyssException">An identity and part added already, or the file cannot be read or written.</exception>
    public void AddFile(AssetGuid id, uint part, PackEntryKind kind, string name, string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(path);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        fixed (byte* idBytes = identity)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_pack_writer_add_file(_handle, idBytes, part, (uint)kind, name, path));
        }
    }

    /// <summary>
    /// Adds <paramref name="name"/> standing for the entry <paramref name="stands"/>, which the pack
    /// then finds by either (<see cref="PackEntryKind.Alias"/>): what an imported file's own path names.
    /// </summary>
    /// <exception cref="AbyssException">An identity and part added already, or the bytes cannot be written.</exception>
    public void AddAlias(AssetGuid id, uint part, string name, string stands)
    {
        ArgumentException.ThrowIfNullOrEmpty(stands);
        Add(id, part, PackEntryKind.Alias, name, System.Text.Encoding.UTF8.GetBytes(stands));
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
                AbyssFfi.abyss_pack_writer_add_image(_handle, idBytes, part, name, &settings, held, (ulong)ktx2.Length));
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
                AbyssFfi.abyss_pack_writer_add_audio(_handle, idBytes, name, &settings, held, (ulong)sound.Length));
        }
    }

    /// <summary>
    /// Adds a compiled variant of a game's shader, as a part after the shader's layout: the GPU it
    /// was compiled for, its switches and its SPIR-V. A web game's pack holds WebGPU's and WebGL2's,
    /// and each browser build of the game reads its own.
    /// </summary>
    /// <exception cref="AbyssException">An identity and part added already, or the bytes cannot be written.</exception>
    public void AddVariant(AssetGuid id, uint part, string name, ShaderTarget target, string switches, ReadOnlySpan<byte> spirv)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(switches);
        ObjectDisposedException.ThrowIf(_handle == 0, this);

        byte[] identity = Pack.Bytes(id);
        fixed (byte* idBytes = identity)
        fixed (byte* held = spirv)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_pack_writer_add_variant(_handle, idBytes, part, name, (uint)target, switches, held, (ulong)spirv.Length));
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
            AbyssFfi.abyss_pack_writer_finish(_handle, &entries, &length, &stored));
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
