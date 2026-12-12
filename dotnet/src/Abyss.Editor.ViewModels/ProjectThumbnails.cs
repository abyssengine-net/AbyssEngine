using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>A picture of an image, or of a slice of one, as a tile of the Project panel shows it.</summary>
/// <param name="Width">How wide the picture is.</param>
/// <param name="Height">How tall.</param>
/// <param name="Pixels">Four bytes a pixel, a row at a time from the top, its alpha not multiplied in.</param>
/// <param name="Exact">
/// Whether it is the image's own pixels one for one - no wider or taller than
/// <see cref="ProjectThumbnails.Largest"/> - so it is enlarged by whole pixels and drawn crisp, as pixel
/// art is; otherwise it was made smaller, and is drawn smooth.
/// </param>
/// <param name="Version">What tells it apart from the picture it replaces, for a texture it is uploaded to.</param>
public sealed record Thumbnail(int Width, int Height, byte[] Pixels, bool Exact, int Version);

/// <summary>
/// Pictures of the project's images for the Project panel's tiles, each read from its file in the
/// background when a tile asks, and read again after the image is reimported.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Of"/> answers at once: the picture, or null while it is being made (the tile shows its
/// icon meanwhile), or the previous picture while a newer one is made. Files are read on pool threads,
/// two at a time, by the engine's reader (<see cref="TextureImporter.Source"/>), which needs no world.
/// </para>
/// <para>
/// An image or slice no larger than <see cref="Largest"/> either way is kept as is, to be enlarged by
/// whole pixels; a larger one is shrunk to fit, each pixel the alpha-weighted average of the pixels
/// under it, so a sprite's edge does not darken (<see cref="Fit"/>). A slice is cut at the image's
/// own pixels, so each frame of a sheet is crisp; the last image read is kept for the next slice of
/// the same sheet.
/// </para>
/// </remarks>
public sealed class ProjectThumbnails
{
    /// <summary>The widest and tallest a picture is kept: an image larger is made smaller to fit it.</summary>
    public const int Largest = 128;

    /// <summary>The widest and tallest an image is read at, for its slices to be cut from it as it is.</summary>
    private const uint Widest = 4096;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, (string Key, Thumbnail? Picture)> _made = new(StringComparer.Ordinal);
    private readonly HashSet<string> _making = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _gate = new(2);
    private (string File, string Version, SourcePicture Picture)? _lastRead;
    private int _version;

    /// <summary>
    /// The picture of <paramref name="id"/> - an image, or a slice of one - read from the image file
    /// <paramref name="file"/>, and of its <paramref name="region"/> alone for a slice: at once, the
    /// one made from that file as <paramref name="version"/> of it, or null while it is being made;
    /// the last one made while one of a new version is, as after the image is imported again, or of a
    /// slice cut anew.
    /// </summary>
    /// <param name="id">What the picture is of, as the panel names it.</param>
    /// <param name="file">The image file, its whole path.</param>
    /// <param name="version">Which version of the file it is: changed, the file is read again.</param>
    /// <param name="region">The slice's rectangle in the image's pixels, from its top left; null for the whole image.</param>
    /// <param name="smooth">Whether it is drawn smooth at any size, as a picture the editor drew is, rather than crisp where it fits.</param>
    /// <param name="packed">
    /// For a packed texture, whose file is no image, its channels, each image by its whole path:
    /// asked for on this thread only when the picture is to be made, and made from them; null for an
    /// image.
    /// </param>
    public Thumbnail? Of(string id, string file, string version, (int X, int Y, int Width, int Height)? region = null, bool smooth = false, Func<IReadOnlyList<PackedChannel>?>? packed = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(version);

        string key = region is { } slice ? $"{version}:{slice.X},{slice.Y},{slice.Width},{slice.Height}" : version;
        Thumbnail? shown;
        lock (_lock)
        {
            bool known = _made.TryGetValue(id, out (string Key, Thumbnail? Picture) made);
            if (known && made.Key == key)
            {
                return made.Picture;
            }

            shown = known ? made.Picture : null;
            if (!_making.Add(id))
            {
                return shown;
            }
        }

        IReadOnlyList<PackedChannel>? channels = packed?.Invoke();
        _ = Task.Run(() => Make(id, key, file, version, region, smooth, channels));
        return shown;
    }

    /// <summary>Waits until every picture asked for so far is made: for tests.</summary>
    public void Finish()
    {
        while (true)
        {
            lock (_lock)
            {
                if (_making.Count == 0)
                {
                    return;
                }
            }

            Thread.Sleep(5);
        }
    }

    /// <summary>
    /// <paramref name="width"/> by <paramref name="height"/> pixels, four bytes each, made to fit
    /// <see cref="Largest"/>: kept as they are where they fit, exact; otherwise made smaller, each new
    /// pixel the average of those under it weighed by their alpha.
    /// </summary>
    public static (int Width, int Height, byte[] Pixels, bool Exact) Fit(byte[] pixels, int width, int height) => FitInto(pixels, width, height, Largest);

    /// <summary>
    /// <paramref name="picture"/> made to fit a square <paramref name="pixels"/> across on the screen,
    /// where it is exact and larger than that: each new pixel the average of those under it, drawn
    /// smooth. Drawn smaller by its nearest pixels, it would lose whole rows and columns - a sheet's
    /// one-pixel lines and dots among them, some kept and some gone. Null where it is drawn as it is.
    /// </summary>
    public static Thumbnail? Shrunk(Thumbnail picture, int pixels)
    {
        ArgumentNullException.ThrowIfNull(picture);
        if (!picture.Exact || pixels < 1 || (picture.Width <= pixels && picture.Height <= pixels))
        {
            return null;
        }

        (int width, int height, byte[] made, _) = FitInto(picture.Pixels, picture.Width, picture.Height, pixels);
        return new Thumbnail(width, height, made, false, picture.Version);
    }

    private static (int Width, int Height, byte[] Pixels, bool Exact) FitInto(byte[] pixels, int width, int height, int largest)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);

        if (width <= largest && height <= largest)
        {
            return (width, height, pixels, true);
        }

        double scale = (double)largest / Math.Max(width, height);
        int across = Math.Max(1, (int)Math.Round(width * scale));
        int down = Math.Max(1, (int)Math.Round(height * scale));
        byte[] made = new byte[across * down * 4];

        for (int y = 0; y < down; y++)
        {
            int top = y * height / down;
            int bottom = Math.Max(top + 1, (y + 1) * height / down);
            for (int x = 0; x < across; x++)
            {
                int left = x * width / across;
                int right = Math.Max(left + 1, (x + 1) * width / across);
                double r = 0, g = 0, b = 0, a = 0;
                for (int sy = top; sy < bottom; sy++)
                {
                    for (int sx = left; sx < right; sx++)
                    {
                        int at = ((sy * width) + sx) * 4;
                        double alpha = pixels[at + 3];
                        r += pixels[at] * alpha;
                        g += pixels[at + 1] * alpha;
                        b += pixels[at + 2] * alpha;
                        a += alpha;
                    }
                }

                int count = (right - left) * (bottom - top);
                int to = ((y * across) + x) * 4;
                if (a > 0)
                {
                    made[to] = (byte)Math.Round(r / a);
                    made[to + 1] = (byte)Math.Round(g / a);
                    made[to + 2] = (byte)Math.Round(b / a);
                }

                made[to + 3] = (byte)Math.Round(a / count);
            }
        }

        return (across, down, made, false);
    }

    /// <summary><paramref name="region"/> of <paramref name="picture"/>, as many pixels as the image has there, kept inside the picture.</summary>
    internal static (int Width, int Height, byte[] Pixels) Cut(SourcePicture picture, (int X, int Y, int Width, int Height) region)
    {
        // An image read smaller than it is has its slices' rectangles made smaller with it.
        double across = picture.SourceWidth == 0 ? 1 : (double)picture.Width / picture.SourceWidth;
        double down = picture.SourceHeight == 0 ? 1 : (double)picture.Height / picture.SourceHeight;
        int left = Math.Clamp((int)Math.Floor(region.X * across), 0, (int)picture.Width - 1);
        int top = Math.Clamp((int)Math.Floor(region.Y * down), 0, (int)picture.Height - 1);
        int width = Math.Clamp((int)Math.Ceiling(region.Width * across), 1, (int)picture.Width - left);
        int height = Math.Clamp((int)Math.Ceiling(region.Height * down), 1, (int)picture.Height - top);

        byte[] cut = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            Array.Copy(picture.Pixels, (((top + row) * (int)picture.Width) + left) * 4, cut, row * width * 4, width * 4);
        }

        return (width, height, cut);
    }

    private async Task Make(string id, string key, string file, string version, (int X, int Y, int Width, int Height)? region, bool smooth, IReadOnlyList<PackedChannel>? packed)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        Thumbnail? made = null;
        try
        {
            SourcePicture picture = packed is null ? Read(file, version) : TextureImporter.SourcePacked(packed, file, Widest);
            (int width, int height, byte[] pixels) = region is { } slice
                ? Cut(picture, slice)
                : ((int)picture.Width, (int)picture.Height, picture.Pixels);
            (int Width, int Height, byte[] Pixels, bool Exact) fitted = Fit(pixels, width, height);
            made = new Thumbnail(fitted.Width, fitted.Height, fitted.Pixels, fitted.Exact && !smooth, Interlocked.Increment(ref _version));
        }
        catch (Exception unread) when (unread is AbyssException or IOException or ArgumentException)
        {
            // A file being written, gone, or no image the engine reads: its tile keeps its icon.
        }
        finally
        {
            _gate.Release();
            lock (_lock)
            {
                _made[id] = (key, made);
                _making.Remove(id);
            }
        }

    }

    /// <summary>The image file as it is, the one read last kept for the next slice of the same sheet.</summary>
    private SourcePicture Read(string file, string version)
    {
        lock (_lock)
        {
            if (_lastRead is { } last && last.File == file && last.Version == version)
            {
                return last.Picture;
            }
        }

        SourcePicture picture = TextureImporter.Source(file, Widest);
        lock (_lock)
        {
            _lastRead = (file, version, picture);
        }

        return picture;
    }
}
