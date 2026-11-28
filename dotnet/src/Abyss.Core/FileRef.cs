using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// A file a component names that the engine has no kind of its own for - what a package bakes and
/// reads back itself, a navmesh - kept by its identity, which the inspector's slot is given by
/// dragging the file onto it from the Project panel, or by the code that made the file.
/// </summary>
/// <remarks>
/// <para>
/// <b>An identity, not a path</b>, so moving or renaming the file never breaks it: a scene writes the
/// path beside it, which is what it falls back on when the identity is not found. A built game's pack
/// carries every file a scene's reference reaches, as it is, and <see cref="World.ReadFile"/> reads it
/// from there, or from the project's folders while the game is edited or played from them.
/// </para>
/// <para>
/// <b>Which files a slot takes</b> is said by <see cref="FileKindAttribute"/> on the field: those
/// ending in its extension. Sixteen bytes, described as one field of two whole numbers, as a
/// <see cref="PrefabRef"/> is.
/// </para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct FileRef : IEquatable<FileRef>
{
    // Laid out as its two halves; see AssetGuid.Low.
    private readonly AssetGuid _id;

    /// <summary>A reference to the file of <paramref name="id"/>.</summary>
    public FileRef(AssetGuid id) => _id = id;

    /// <summary>No file.</summary>
    public static FileRef None => default;

    /// <summary>Whether this names no file.</summary>
    public bool IsNone => !_id.Known;

    /// <summary>The file's identity; <see cref="AssetGuid.None"/> for none.</summary>
    public AssetGuid Id => _id;

    /// <summary>Two references to one file.</summary>
    public static bool operator ==(FileRef left, FileRef right) => left.Equals(right);

    /// <summary>Two references to different files.</summary>
    public static bool operator !=(FileRef left, FileRef right) => !left.Equals(right);

    /// <inheritdoc/>
    public bool Equals(FileRef other) => _id == other._id;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FileRef other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _id.GetHashCode();

    /// <summary>The identity, or <c>none</c>.</summary>
    public override string ToString() => IsNone ? "none" : Id.ToString();
}

/// <remarks>Files a component names, read as they are; see <see cref="FileRef"/>.</remarks>
public sealed partial class World
{
    /// <summary>
    /// The file <paramref name="file"/> names, as it is: from the pack the game plays from, which
    /// carries every file a scene's reference reaches, or from the project's folders while the game is
    /// edited or played from them. Read again each time it is asked for; what is made of it is the
    /// asker's to keep.
    /// </summary>
    /// <remarks>Safe from any system, parallel ones included: a read is made under the world's assets.</remarks>
    /// <exception cref="KeyNotFoundException">It names nothing, or nothing the game has.</exception>
    public byte[] ReadFile(FileRef file)
    {
        ThrowIfDisposed();
        if (file.IsNone)
        {
            throw new KeyNotFoundException("The reference names no file.");
        }

        lock (_assets)
        {
            string path = PathOf(file.Id) ?? throw new KeyNotFoundException($"No file the game has is {file.Id}.");
            if (Packed(path) is { Kind: PackEntryKind.File } packed && packed.Pack.Read(path) is { } written)
            {
                return written;
            }

            if (SceneLoader.Database.FileOf(path) is { } onDisk && File.Exists(onDisk))
            {
                return File.ReadAllBytes(onDisk);
            }

            throw new KeyNotFoundException($"{path} is in neither the game's packs nor its folders.");
        }
    }

    /// <summary>
    /// Writes <paramref name="bytes"/> to the file <paramref name="path"/> under the project's assets,
    /// its folders made where they are not there, and gives a reference to it: what a plugin bakes in
    /// the editor, a navmesh beside its scene. The file keeps its identity when it is written again.
    /// </summary>
    /// <remarks>The project is scanned again, so the new file has its identity at once. Engine thread.</remarks>
    /// <param name="path">Where, relative to the assets, with forward slashes: <c>scenes/Level1/Ground.abynav</c>.</param>
    /// <param name="bytes">What it holds.</param>
    /// <exception cref="InvalidOperationException">No project is open, whose assets it would be among.</exception>
    /// <exception cref="ArgumentException">The path leaves the assets.</exception>
    public FileRef SaveAssetFile(string path, ReadOnlySpan<byte> bytes)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(path);
        AssetDatabase database = SceneLoader.Database;
        if (database.Root.Length == 0)
        {
            throw new InvalidOperationException("No project is open, so there are no assets to write a file among.");
        }

        string root = Path.GetFullPath(database.Root);
        string file = Path.GetFullPath(Path.Combine(root, path));
        if (!file.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"'{path}' is not among the assets.", nameof(path));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes.ToArray());
        string relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
        AssetGuid id = database.IdOf(relative);
        if (!id.Known)
        {
            database.Refresh();
            id = database.IdOf(relative);
        }

        return new FileRef(id);
    }

    /// <summary>The file <paramref name="file"/> names, as <see cref="ReadFile"/> reads it; false where it names nothing the game has.</summary>
    public bool TryReadFile(FileRef file, out byte[] bytes)
    {
        try
        {
            bytes = ReadFile(file);
            return true;
        }
        catch (Exception refused) when (refused is KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            bytes = [];
            return false;
        }
    }
}

/// <summary>
/// Says which files a <see cref="FileRef"/> field's slot takes: those ending in
/// <see cref="Extension"/>, which a package's own kind of file is known by - <c>.abynav</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Field, Inherited = false)]
public sealed class FileKindAttribute : Attribute
{
    /// <summary>The slot takes the files ending in <paramref name="extension"/>, its dot included.</summary>
    public FileKindAttribute(string extension) => Extension = extension;

    /// <summary>The ending of the files the slot takes, its dot included: <c>.abynav</c>.</summary>
    public string Extension { get; }
}
