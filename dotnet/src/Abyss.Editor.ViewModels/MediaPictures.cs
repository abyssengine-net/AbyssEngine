using System.Collections.Concurrent;
using System.IO.Compression;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Editor.ViewModels;

/// <summary>A picture read to be shown: its pixels, four bytes each, or why it cannot be shown.</summary>
/// <param name="Width">Its width in pixels as read, no more than <see cref="MediaPictures.Largest"/>.</param>
/// <param name="Height">Its height in pixels as read.</param>
/// <param name="Pixels">Its pixels, RGBA, row by row; null where it cannot be shown.</param>
/// <param name="Problem">Why it cannot be shown; null where it can.</param>
/// <param name="Version">Which reading of it this is, so one read again is drawn again.</param>
public sealed record ShownPicture(int Width, int Height, byte[]? Pixels, string? Problem, int Version);

/// <summary>
/// The pictures the Package Manager shows of a package - its README's, and its store page's gallery's - each read the
/// first time it is shown, in the background, and kept as pixels; those shown least lately let go once they take
/// more than <see cref="Budget"/>, to be read again if they are shown again.
/// </summary>
/// <remarks>
/// A picture on the web is downloaded once into the store's <see cref="StoreMediaFiles"/>, by its key: a version's
/// pictures never change, nor does a gallery's file of one id; and one in an archive is written there from it. Interface
/// thread, but for the reading.
/// </remarks>
public sealed class MediaPictures
{
    /// <summary>How wide or tall a picture is read at most, in pixels: as large as the window shows one.</summary>
    public const uint Largest = 1280;

    /// <summary>How many bytes of pixels are kept at most before the pictures shown least lately are let go.</summary>
    public const long Budget = 192L * 1024 * 1024;

    /// <summary>The most a picture's file downloads: the store keeps none larger than 5 MB.</summary>
    private const long MostBytes = 16_000_000;

    private readonly StoreMediaFiles _files;
    private readonly ConcurrentDictionary<string, ShownPicture> _read = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _shownAt = new(StringComparer.Ordinal);
    private readonly long _budget;
    private long _clock;
    private int _version;
    private int _landed;
    private int _landedSeen;

    /// <param name="files">Where the pictures of the web, and of archives, are kept.</param>
    public MediaPictures(StoreMediaFiles files)
        : this(files, Budget)
    {
    }

    /// <param name="files">Where the pictures of the web, and of archives, are kept.</param>
    /// <param name="budget">How many bytes of pixels are kept at most: <see cref="Budget"/>, or less for a test.</param>
    internal MediaPictures(StoreMediaFiles files, long budget)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
        _budget = budget;
    }

    /// <summary>How many bytes of pixels are kept now.</summary>
    public long Kept => _read.Values.Sum(picture => picture.Pixels?.LongLength ?? 0);

    /// <summary>
    /// The picture <paramref name="source"/> names, as read: asked for in the background the first time it is wanted,
    /// and null until it is read.
    /// </summary>
    public ShownPicture? Of(PictureSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _shownAt[source.Key] = ++_clock;

        // Room is made here, on the interface's thread, the first time a picture is asked for after another was read.
        int landed = Volatile.Read(ref _landed);
        if (landed != _landedSeen)
        {
            _landedSeen = landed;
            LetGo();
        }

        if (_read.TryGetValue(source.Key, out ShownPicture? read))
        {
            return read;
        }

        if (_asked.Add(source.Key))
        {
            int version = ++_version;
            _ = Task.Run(async () =>
            {
                ShownPicture picture = await ReadAsync(source, version).ConfigureAwait(false);
                _read[source.Key] = picture;
                Interlocked.Increment(ref _landed);
            });
        }

        return null;
    }

    /// <summary>Lets go of the pictures shown least lately while more than the budget is kept, the one shown last never.</summary>
    private void LetGo()
    {
        long kept = Kept;
        if (kept <= _budget)
        {
            return;
        }

        foreach (string key in _shownAt.OrderBy(shown => shown.Value).Select(shown => shown.Key).ToList())
        {
            if (kept <= _budget || _shownAt[key] == _clock)
            {
                break;
            }

            if (_read.TryRemove(key, out ShownPicture? gone))
            {
                kept -= gone.Pixels?.LongLength ?? 0;
                _asked.Remove(key);
                _shownAt.Remove(key);
            }
        }
    }

    private async Task<ShownPicture> ReadAsync(PictureSource source, int version)
    {
        try
        {
            string file = await FileOfAsync(source).ConfigureAwait(false);
            SourcePicture picture = TextureImporter.Source(file, Largest);
            return new ShownPicture((int)picture.Width, (int)picture.Height, picture.Pixels, null, version);
        }
        catch (Exception unread) when (unread is SiteException or AbyssException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new ShownPicture(0, 0, null, unread.Message, version);
        }
    }

    /// <summary>The file a picture is read from: its own, or one it was written into from its archive or downloaded into.</summary>
    private async Task<string> FileOfAsync(PictureSource source)
    {
        if (source.File is { } own && source.Entry is null)
        {
            return own;
        }

        if (source.Url is { } url)
        {
            return await _files.FetchAsync(source.Key, url, "", MostBytes).ConfigureAwait(false);
        }

        string file = _files.FileOf(source.Key);
        if (File.Exists(file))
        {
            return file;
        }

        if (source.File is { } archive && source.Entry is { } path)
        {
            Directory.CreateDirectory(_files.Folder);
            using ZipArchive zip = ZipFile.OpenRead(archive);
            ZipArchiveEntry entry = zip.GetEntry(path) ?? throw new IOException($"{Path.GetFileName(archive)} has no {path}.");
            if (entry.Length > MostBytes)
            {
                throw new IOException($"{path} is larger than a package's picture can be.");
            }

            string part = file + ".part";
            entry.ExtractToFile(part, overwrite: true);
            File.Move(part, file, overwrite: true);
            return file;
        }

        throw new IOException($"{source.Key} says nowhere to read it from.");
    }
}
