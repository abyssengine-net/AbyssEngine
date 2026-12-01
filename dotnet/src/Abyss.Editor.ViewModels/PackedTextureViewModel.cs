using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// A packed texture's channels, shown above its import settings: for each of red, green, blue and
/// alpha, the image it reads and which of its channels, turned over or not, or the number it holds;
/// written to its file by Apply.
/// </summary>
/// <remarks>
/// <b>Held until Apply</b>, as the import settings below them are, which writes them to its file and
/// imports the texture again; Revert puts back what the file says. An image is named by its identity
/// and its path, as a material names its textures, so a moved one is still read; one that is itself
/// made on import, a noise or a packed texture, or a cubemap, is not taken.
/// </remarks>
public sealed class PackedTextureViewModel
{
    private readonly string _file;
    private readonly string _path;
    private readonly AssetDatabase _database;
    private PackedTextureFile _saved = new();
    private PackedTextureFile _packed = new();

    /// <summary>The packed texture at <paramref name="path"/>, whose file is at <paramref name="file"/>, read as it is now.</summary>
    /// <param name="file">The file's whole path.</param>
    /// <param name="path">Its path under the asset root, which none of its channels may read.</param>
    /// <param name="database">The project's files, which its images are found in.</param>
    internal PackedTextureViewModel(string file, string path, AssetDatabase database)
    {
        _file = file;
        _path = path;
        _database = database;
        Reload();
    }

    /// <summary>What its channels say now, whether or not they have been written.</summary>
    public PackedTextureFile Packed => _packed;

    /// <summary>Whether its channels differ from what its file says.</summary>
    public bool Changed => _packed != _saved;

    /// <summary>Why its file could not be read or written; null where it was.</summary>
    public string? Problem { get; private set; }

    /// <summary>Every layout a list offers.</summary>
    public static IReadOnlyList<PackedTextureLayout> LayoutOptions { get; } = Enum.GetValues<PackedTextureLayout>();

    /// <summary>Every channel of an image a list offers to read.</summary>
    public static IReadOnlyList<PackedChannelSource> SourceOptions { get; } = Enum.GetValues<PackedChannelSource>();

    /// <summary>What its channels are named by.</summary>
    public PackedTextureLayout Layout
    {
        get => _packed.Layout;
        set => _packed = _packed with { Layout = value };
    }

    /// <summary>The channel at <paramref name="index"/>, 0 red to 3 alpha, as it says now.</summary>
    public PackedTextureChannel ChannelAt(int index) => _packed.Channels[index];

    /// <summary>What the channel at <paramref name="index"/> is called on its row: its color, and what reads it where its layout says, <c>Green (Roughness)</c>.</summary>
    public string LabelOf(int index) => PackedTextureFile.RoleOf(_packed.Layout, index) is { } role
        ? $"{PackedTextureFile.ChannelNames[index]} ({role})"
        : PackedTextureFile.ChannelNames[index];

    /// <summary>The image the channel at <paramref name="index"/> reads, by its path under the asset root as its identity finds it now; null for none.</summary>
    public string? TextureOf(int index)
    {
        PackedTextureChannel channel = ChannelAt(index);
        return channel.Filled ? _database.Resolve(channel.Id, channel.Texture) ?? channel.Texture : null;
    }

    /// <summary>Whether the channel at <paramref name="index"/> reads an image the project does not have.</summary>
    public bool IsMissing(int index) => TextureOf(index) is { } texture && !_database.IdOf(texture).Known;

    /// <summary>Whether a channel may read <paramref name="path"/>: an image of the project read as one, not itself made on import, nor a cubemap.</summary>
    public bool Takes(string path) =>
        !string.Equals(path, _path, StringComparison.OrdinalIgnoreCase) && PackedTextureFile.Readable(path, _database);

    /// <summary>Has the channel at <paramref name="index"/> read <paramref name="path"/>, or nothing for null, which its number then holds.</summary>
    /// <returns>Whether it does now: not for an image it may not read; see <see cref="Takes"/>.</returns>
    public bool Pick(int index, string? path)
    {
        PackedTextureChannel channel = ChannelAt(index);
        if (path is null)
        {
            Write(index, channel with { Id = AssetGuid.None, Texture = null });
            return true;
        }

        if (!Takes(path))
        {
            return false;
        }

        Write(index, channel with { Id = _database.IdOf(path), Texture = path });
        return true;
    }

    /// <summary>Has the channel at <paramref name="index"/> read <paramref name="from"/> of its image.</summary>
    public void SetFrom(int index, PackedChannelSource from) => Write(index, ChannelAt(index) with { From = from });

    /// <summary>Has the channel at <paramref name="index"/> turn what it reads over, or not.</summary>
    public void SetInvert(int index, bool invert) => Write(index, ChannelAt(index) with { Invert = invert });

    /// <summary>Has the channel at <paramref name="index"/> hold <paramref name="value"/> where it reads no image, from 0 to 1.</summary>
    public void SetValue(int index, float value) =>
        Write(index, ChannelAt(index) with { Value = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 0f });

    /// <summary>Reads its file again, as it is on disk now, what was not written let go of.</summary>
    public void Reload()
    {
        try
        {
            PackedTextureFile? read = PackedTextureFile.Read(File.ReadAllText(_file));
            _saved = read ?? new PackedTextureFile();
            _packed = _saved;
            Problem = read is null ? $"{System.IO.Path.GetFileName(_file)} is no packed texture's file of version {PackedTextureFile.Format}" : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{System.IO.Path.GetFileName(_file)} could not be read: {error.Message}";
        }
    }

    /// <summary>Writes its channels to its file, as Apply does; whether they were, <see cref="Problem"/> saying why not.</summary>
    internal bool Save()
    {
        try
        {
            File.WriteAllText(_file, _packed.ToJson());
            _saved = _packed;
            Problem = null;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Problem = $"{System.IO.Path.GetFileName(_file)} could not be written: {error.Message}";
            return false;
        }
    }

    /// <summary>Puts back what its file says, as Revert does.</summary>
    internal void Restore() => _packed = _saved;

    private void Write(int index, PackedTextureChannel channel) => _packed = _packed.With(index, channel);
}
