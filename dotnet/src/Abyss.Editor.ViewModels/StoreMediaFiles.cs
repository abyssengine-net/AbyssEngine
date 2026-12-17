using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The files of the store's media the Package Manager shows - pictures, sounds, videos and models - each downloaded
/// once into a folder, named by a key that stays its own as long as its file is the same.
/// </summary>
/// <remarks>
/// A file being downloaded is downloaded once however many ask for it, each waiting for the same download; a download
/// that fails is tried again the next time it is asked for. Any thread.
/// </remarks>
public sealed class StoreMediaFiles
{
    private readonly Func<Uri, string, long, CancellationToken, Task> _download;
    private readonly ConcurrentDictionary<string, Lazy<Task<string>>> _downloading = new(StringComparer.Ordinal);

    /// <param name="folder">The folder the files are kept in.</param>
    /// <param name="download">Downloads a web address into a file, refusing one larger than the bytes given (<see cref="AbyssSite.MediaAsync"/>).</param>
    public StoreMediaFiles(string folder, Func<Uri, string, long, CancellationToken, Task> download)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(download);
        Folder = folder;
        _download = download;
    }

    /// <summary>The folder the files are kept in.</summary>
    public string Folder { get; }

    /// <summary>The file the media <paramref name="key"/> names is kept in, there or not: a hash of the key, then <paramref name="extension"/>.</summary>
    /// <param name="key">What names it.</param>
    /// <param name="extension">What its file's name ends in, <c>.mp3</c>, for what reads it by its name; empty for nothing.</param>
    public string FileOf(string key, string extension = "")
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(extension);
        return Path.Combine(Folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..32] + extension);
    }

    /// <summary>
    /// The file of the media <paramref name="key"/> names: the one kept, or, where there is none, <paramref name="url"/>
    /// downloaded into it.
    /// </summary>
    /// <param name="key">What names it.</param>
    /// <param name="url">Where it is downloaded from.</param>
    /// <param name="extension">What its file's name ends in; see <see cref="FileOf"/>.</param>
    /// <param name="most">The most bytes it may be; one larger is refused.</param>
    /// <exception cref="SiteException">It could not be downloaded, or is larger than <paramref name="most"/>.</exception>
    /// <exception cref="IOException">It could not be written.</exception>
    public Task<string> FetchAsync(string key, Uri url, string extension, long most)
    {
        ArgumentNullException.ThrowIfNull(url);
        string file = FileOf(key, extension);
        if (File.Exists(file))
        {
            return Task.FromResult(file);
        }

        Lazy<Task<string>> download = _downloading.GetOrAdd(file, _ => new Lazy<Task<string>>(() => DownloadAsync(url, file, most)));
        return download.Value;
    }

    private async Task<string> DownloadAsync(Uri url, string file, long most)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            await _download(url, file, most, CancellationToken.None).ConfigureAwait(false);
            return file;
        }
        finally
        {
            _downloading.TryRemove(file, out _);
        }
    }

    /// <summary>What a store's media file's name ends in, from its address: <c>.mp3</c>; empty where it says none.</summary>
    /// <param name="url">Its address.</param>
    public static string ExtensionOf(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string extension = Path.GetExtension(url.AbsolutePath).ToLowerInvariant();
        return extension.Length is > 1 and <= 5 && extension[1..].All(char.IsAsciiLetterOrDigit) ? extension : "";
    }
}
