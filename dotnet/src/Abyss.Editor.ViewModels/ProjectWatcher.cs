using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// Watches the project's top-level folders - the assets, and a game's scripts - for files and
/// folders coming, going and being renamed, so the project browser is read again when something
/// else changes it.
/// </summary>
/// <remarks>
/// <para>
/// <b>What changes on disk shows by itself.</b> A texture saved from a paint program, a folder
/// copied in with the platform's own file browser, a file deleted there: each shows in the browser
/// without a Refresh.
/// </para>
/// <para>
/// <b>Only names, not contents.</b> The browser shows what is there, and a file written again under
/// the same name is still there; so a change inside a file is not listened for at all.
/// </para>
/// <para>
/// <b>A sidecar coming or going is not a change.</b> The editor writes one for every file it has
/// just been given, and hearing that as a change would read the project again because it had just
/// been read.
/// </para>
/// <para>
/// <b>Read once things are quiet.</b> The platform reports a folder of a thousand files copied in
/// as a thousand events, on a thread of its own. Each one only notes when it came; the browser asks
/// <see cref="Due"/> from its own thread, which says yes once, after <see cref="Quiet"/> has passed
/// with nothing new. A report the platform had to drop because too many came at once is heard as a
/// change too, since what was dropped is not known.
/// </para>
/// </remarks>
public sealed class ProjectWatcher : IDisposable
{
    /// <summary>How long nothing has to change before the project is read again.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(250);

    /// <summary>Each folder watched, and everything in it, by its whole path.</summary>
    private readonly Dictionary<string, FileSystemWatcher> _watchers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each folder not on the disk, by its whole path, waited for in the folder it would be in.</summary>
    private readonly Dictionary<string, FileSystemWatcher> _awaited = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The clock <see cref="Quiet"/> is measured by.</summary>
    private readonly TimeProvider _clock;

    /// <summary>When the last change was heard, as a timestamp of <see cref="_clock"/>; zero for none since the last read.</summary>
    private long _heard;

    /// <summary>How many changes have been heard, sidecars left out; read by tests, which wait for a burst to have arrived.</summary>
    private int _changes;

    /// <summary>Starts watching a folder and everything in it.</summary>
    /// <param name="root">The asset root. One that cannot be watched - missing, say - is watched by nothing.</param>
    /// <param name="clock">The clock <see cref="Quiet"/> is measured by; the system's for none.</param>
    public ProjectWatcher(string root, TimeProvider? clock = null)
        : this([root], clock)
    {
    }

    /// <summary>Starts watching folders and everything in them: the project's top-level folders.</summary>
    /// <param name="folders">Whole paths. One that cannot be watched - missing, say - is watched by nothing, and waited for; see <see cref="Follow"/>.</param>
    /// <param name="clock">The clock <see cref="Quiet"/> is measured by; the system's for none.</param>
    public ProjectWatcher(IEnumerable<string> folders, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(folders);
        _clock = clock ?? TimeProvider.System;
        Follow(folders);
    }

    /// <summary>How many changes have been heard since it started, sidecars left out.</summary>
    internal int Changes => Volatile.Read(ref _changes);

    /// <summary>Whether anything is being watched: false when no folder could be.</summary>
    public bool Watching => _watchers.Count > 0;

    /// <summary>How many of the folders are being watched.</summary>
    public int Watched => _watchers.Count;

    /// <summary>
    /// Watches each of <paramref name="folders"/> that is not watched yet, and everything in it, as
    /// the project's top-level folders change: a game's rust folder, say, shown once it has a file.
    /// One not on the disk is waited for in the folder it would be in, so it coming is heard as a
    /// change, and is watched itself at the next call; one watched and gone is waited for again.
    /// </summary>
    /// <param name="folders">Whole paths.</param>
    public void Follow(IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);

        foreach (string folder in folders)
        {
            ArgumentNullException.ThrowIfNull(folder);

            if (folder.Length == 0)
            {
                continue;
            }

            string whole = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
            if (_watchers.TryGetValue(whole, out FileSystemWatcher? watched))
            {
                if (Directory.Exists(whole))
                {
                    continue;
                }

                watched.Dispose();
                _watchers.Remove(whole);
            }

            bool there = Directory.Exists(whole);
            if (there && Watch(whole, null) is { } watcher)
            {
                _watchers[whole] = watcher;
            }

            // Waited for in the folder above while it is not there, and on a Mac while it is too: there a folder's own
            // watcher hears nothing of it deleted with what is in it, not even an error, where the one above hears it go.
            bool wait = !there || OperatingSystem.IsMacOS();
            if (!wait && _awaited.Remove(whole, out FileSystemWatcher? waited))
            {
                waited.Dispose();
            }
            else if (wait && !_awaited.ContainsKey(whole) && Path.GetDirectoryName(whole) is { } above && Directory.Exists(above) && Watch(above, Path.GetFileName(whole)) is { } waiter)
            {
                _awaited[whole] = waiter;
            }
        }
    }

    /// <summary>A watcher of a folder and everything in it, or of the one folder named in it alone; null where none can be made.</summary>
    private FileSystemWatcher? Watch(string folder, string? named)
    {
        FileSystemWatcher? watcher = null;
        try
        {
            watcher = named is null
                ? new FileSystemWatcher(folder)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,

                    // The most the platform keeps for a burst, 64 KB, rather than 8: a folder copied in
                    // is many events at once, and every one lost is a reason to read the whole project.
                    InternalBufferSize = 64 * 1024,
                }
                : new FileSystemWatcher(folder, named)
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.DirectoryName,
                };

            watcher.Created += Heard;
            watcher.Deleted += Heard;
            watcher.Renamed += Heard;
            watcher.Error += (_, _) => Mark();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception error) when (error is IOException or ArgumentException or PlatformNotSupportedException)
        {
            watcher?.Dispose();
            return null;
        }
    }

    /// <summary>
    /// Whether something came or went and nothing has since for <see cref="Quiet"/>: true once for
    /// each burst of changes, and then false until the next.
    /// </summary>
    public bool Due()
    {
        long heard = Interlocked.Read(ref _heard);

        if (heard == 0 || _clock.GetElapsedTime(heard) < Quiet)
        {
            return false;
        }

        // Unless another change arrived between the read and now, which starts the wait again.
        return Interlocked.CompareExchange(ref _heard, 0, heard) == heard;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (FileSystemWatcher watcher in _watchers.Values.Concat(_awaited.Values))
        {
            watcher.Dispose();
        }

        _watchers.Clear();
        _awaited.Clear();
    }

    private void Heard(object sender, FileSystemEventArgs change)
    {
        // A rename is a sidecar's only if it was one and still is: a file renamed to or from one
        // changes what there is.
        bool sidecar = IsSidecar(change.FullPath)
            && (change is not RenamedEventArgs renamed || IsSidecar(renamed.OldFullPath));

        if (!sidecar)
        {
            Mark();
        }
    }

    private void Mark()
    {
        Interlocked.Exchange(ref _heard, Math.Max(1, _clock.GetTimestamp()));
        Interlocked.Increment(ref _changes);
    }

    private static bool IsSidecar(string path) =>
        Path.GetExtension(path).Equals(AssetDatabase.Sidecar, StringComparison.OrdinalIgnoreCase);
}
