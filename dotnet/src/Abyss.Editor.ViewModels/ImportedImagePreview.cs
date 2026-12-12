using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The picture of an image an importer made, at its file's Inspector's foot, as a texture's import
/// is shown: what the GPU is given, a mipmap at a time, its color or one of its channels, read from
/// the import the editor keeps of it in the cache.
/// </summary>
/// <remarks>
/// Made again by its file's Inspector each time the file is imported again, the mipmap and the
/// channel shown kept; read on the interface thread, as a texture's preview is, the picture being
/// no larger than <see cref="ImportViewModel.PreviewSize"/>.
/// </remarks>
public sealed class ImportedImagePreview
{
    private readonly string _artifact;
    private uint _level;
    private PreviewChannel _channel;

    /// <param name="artifact">The image's import in the cache, its whole path.</param>
    /// <param name="image">What is kept beside it.</param>
    /// <param name="before">The preview of the same image before it was imported again, whose mipmap and channel it keeps; null for none.</param>
    internal ImportedImagePreview(string artifact, ImportedImageInfo image, ImportedImagePreview? before)
    {
        _artifact = artifact;
        Image = image;
        _channel = before?._channel ?? PreviewChannel.Rgb;
        _level = Math.Min(before?._level ?? 0, Levels - 1);
        Show();
    }

    /// <summary>What is kept of the image beside its import.</summary>
    public ImportedImageInfo Image { get; }

    /// <summary>How many mipmaps it has, its own size counted: one with none, or where that was not kept.</summary>
    public uint Levels => Image.Made is { Levels: > 0 and var levels } ? levels : 1;

    /// <summary>The mipmap shown, from zero, its own size.</summary>
    public uint Level
    {
        get => _level;
        set
        {
            if (Assignment.Changed(ref _level, Math.Min(value, Levels - 1)))
            {
                Show();
            }
        }
    }

    /// <summary>Which of its channels is shown.</summary>
    public PreviewChannel Channel
    {
        get => _channel;
        set
        {
            if (Assignment.Changed(ref _channel, value))
            {
                Show();
            }
        }
    }

    /// <summary>The picture's pixels, or null where its import cannot be read.</summary>
    public TexturePreview? Picture { get; private set; }

    /// <summary>A number that changes whenever <see cref="Picture"/> does, so a panel uploads it once.</summary>
    public int Version { get; private set; }

    /// <summary>
    /// What it shows, in words, as a texture's preview says it: its size from its source's, its
    /// format, its mipmaps and what they take, and which mipmap is shown.
    /// </summary>
    public string Info
    {
        get
        {
            if (Image.Made is not { } made)
            {
                return $"{Image.Width} × {Image.Height}";
            }

            string mips = made.Levels <= 1 ? "no mipmaps" : $"{made.Levels} mipmaps";
            string shown = made.Levels > 1 ? $" · showing mip {_level}: {Math.Max(1, made.Width >> (int)_level)} × {Math.Max(1, made.Height >> (int)_level)}" : string.Empty;
            return $"{made.Width} × {made.Height} from {Image.Width} × {Image.Height} · {made.FormatName} · {mips} · {ImportViewModel.Bytes(made.Bytes)}{shown}";
        }
    }

    private void Show()
    {
        TexturePreview? picture = null;
        try
        {
            picture = TextureImporter.Preview(_artifact, _level, 0, _channel, ImportViewModel.PreviewSize);
        }
        catch (AbyssException)
        {
            // Being written, or gone with the cache: shown again as its file is imported again.
        }

        Picture = picture;
        Version++;
    }
}
