using System.Collections.Concurrent;
using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Watches a folder for a file of one kind being saved - a game's shaders, its material files - so
/// the engine reads it again and what is drawn with it changes while the editor is open.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is in a file, unlike <see cref="ProjectWatcher"/></b>, which hears files coming and
/// going: saving a shader or a material writes the file it was, and that is the change that matters here.
/// </para>
/// <para>
/// <b>Read once things are quiet.</b> A code editor saving a file is several writes - some write a
/// file beside it and rename it over - so each change only notes the file and when it came, and
/// <see cref="Due"/>, asked from the editor's own thread, gives the files once
/// <see cref="ProjectWatcher.Quiet"/> has passed with nothing new.
/// </para>
/// </remarks>
public sealed class SaveWatcher : IDisposable
{
    private readonly FileSystemWatcher? _watcher;
    private readonly string _folder;
    private readonly ConcurrentDictionary<string, byte> _saved = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>When the last save was heard, as a <see cref="Stopwatch"/> timestamp; zero for none.</summary>
    private long _heard;

    /// <summary>Starts watching a folder and everything in it for files of one kind.</summary>
    /// <param name="folder">The whole path. One that cannot be watched - missing, say - is watched by nothing.</param>
    /// <param name="filter">Which files: <c>*.w?sl</c>, a game's shaders, WESL and WGSL, or <c>*.mat</c>, its material files.</param>
    public SaveWatcher(string folder, string filter)
        : this(folder, [filter])
    {
    }

    /// <summary>Starts watching a folder and everything in it for files of several kinds: <see cref="ImportedFiles"/>, say.</summary>
    /// <param name="folder">The whole path. One that cannot be watched - missing, say - is watched by nothing.</param>
    /// <param name="filters">Which files, a pattern each: <c>*.png</c>, <c>*.wav</c>.</param>
    public SaveWatcher(string folder, IEnumerable<string> filters)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(filters);
        _folder = folder;

        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            return;
        }

        try
        {
            _watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
            };

            foreach (string filter in filters)
            {
                _watcher.Filters.Add(filter);
            }

            _watcher.Changed += Heard;
            _watcher.Created += Heard;
            _watcher.Renamed += Heard;
            _watcher.EnableRaisingEvents = true;
        }
        catch (Exception error) when (error is IOException or ArgumentException or PlatformNotSupportedException)
        {
            _watcher?.Dispose();
            _watcher = null;
        }
    }

    /// <summary>
    /// The files the editor imports, a pattern each - images, models and the files a model reads beside it, a
    /// glTF's buffers and an OBJ's material library, and sounds - whose save over in place is imported again,
    /// which <see cref="ProjectWatcher"/>, hearing names alone, does not hear.
    /// </summary>
    public static IReadOnlyList<string> ImportedFiles { get; } =
        [.. TextureImporter.Extensions.Concat(ModelImporter.Extensions).Concat([".bin", ".mtl"]).Concat(AudioImport.Extensions).Select(extension => "*" + extension)];

    /// <summary>Whether the folder is being watched.</summary>
    public bool Watching => _watcher is not null;

    /// <summary>
    /// The files saved since the last time this said any, relative to the folder with <c>/</c>
    /// between names, once nothing has been saved for <see cref="ProjectWatcher.Quiet"/>; none until
    /// then.
    /// </summary>
    public IReadOnlyList<string> Due()
    {
        long heard = Interlocked.Read(ref _heard);

        if (heard == 0 || Stopwatch.GetElapsedTime(heard) < ProjectWatcher.Quiet
            || Interlocked.CompareExchange(ref _heard, 0, heard) != heard)
        {
            return [];
        }

        string[] saved = [.. _saved.Keys.Order(StringComparer.Ordinal)];
        foreach (string path in saved)
        {
            _saved.TryRemove(path, out _);
        }

        return saved;
    }

    /// <inheritdoc/>
    public void Dispose() => _watcher?.Dispose();

    private void Heard(object sender, FileSystemEventArgs change)
    {
        string relative = Path.GetRelativePath(_folder, change.FullPath).Replace('\\', '/');
        _saved[relative] = 0;
        Interlocked.Exchange(ref _heard, Math.Max(1, Stopwatch.GetTimestamp()));
    }
}
