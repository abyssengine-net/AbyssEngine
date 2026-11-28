using Abyss.Core;
using Abyss.Core.Scenes;

namespace Abyss.Editor.ViewModels;

/// <summary>When the editor backs up the open scene's unsaved changes; see <see cref="SceneBackups"/>.</summary>
public enum SceneBackupMode
{
    /// <summary>Never.</summary>
    Off,

    /// <summary>Every ten minutes of editing that has changes no backup holds.</summary>
    EveryTenMinutes,

    /// <summary>
    /// Every ten minutes of editing, and as Play is pressed: a game that hangs the editor as it plays
    /// does so where no timer runs, so the changes made just before it are the ones to keep.
    /// </summary>
    EveryTenMinutesAndAtPlay,
}

/// <summary>A backup of a scene found in the project's cache, written after the scene's file was.</summary>
/// <param name="Key">Which scene's: its file's identity, or <see cref="SceneBackups.Untitled"/>.</param>
/// <param name="Path">Where it is, whole.</param>
/// <param name="Written">When it was written, in UTC.</param>
public sealed record SceneBackup(string Key, string Path, DateTime Written);

/// <summary>
/// Backups of the open scene's unsaved changes, kept in the project's cache, so a crash, or a game that
/// hangs the editor as it plays, loses ten minutes of work at most; see <see cref="SceneBackupMode"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>One file a scene</b>, an ordinary scene file at <c>cache/backups/&lt;id&gt;.scene</c>, named by
/// the scene file's identity so a scene moved or renamed keeps its backup; <c>untitled.scene</c> for a
/// scene no file holds. See <see cref="KeyOf"/>.
/// </para>
/// <para>
/// <b>Written off the engine thread.</b> The scene is captured where the world is, and the document
/// written by the thread pool into a file beside the backup, then moved over it, so a crash in the middle
/// leaves the backup before. A write still going finishes before anything else here touches the folder:
/// a save's delete never comes before the write it follows.
/// </para>
/// <para>
/// <b>A backup lasts as long as its changes are unsaved.</b> A save deletes it, so does a scene left
/// without saving and a quit, which asks about the changes first. One found as a scene opens is what a
/// crash or a hang left.
/// </para>
/// </remarks>
public sealed class SceneBackups
{
    /// <summary>The folder under a project's <c>cache</c> they are kept in.</summary>
    public const string FolderName = "backups";

    /// <summary>The name of the backup of a scene no file holds.</summary>
    public const string Untitled = "untitled";

    /// <summary>How long a scene's changes go without a backup, at most, while it is edited.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>How long anything here waits for a write still going before going on without it.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly Lock _gate = new();
    private Task _writing = Task.CompletedTask;
    private string? _problem;

    /// <summary>The backup this editor wrote of the open scene, or restored it from; null for none.</summary>
    private string? _written;

    /// <summary>The <see cref="History.Edits"/> the backup of the open scene holds; null for none.</summary>
    private int? _holds;

    /// <summary>The <see cref="History.Edits"/> the open scene could not be captured at, so it is not tried again until it changes; null for none.</summary>
    private int? _refused;

    /// <summary>
    /// The last time <see cref="Due"/> found nothing to back up, on the clock it is given: the open scene's
    /// changes have gone without a backup since.
    /// </summary>
    private TimeSpan _since;

    /// <summary>Backups kept in <paramref name="folder"/>.</summary>
    public SceneBackups(string folder)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        Folder = Path.GetFullPath(folder);
    }

    /// <summary>The backups of a project: <c>cache/backups</c> in <paramref name="home"/>.</summary>
    public static SceneBackups InProject(string home)
    {
        ArgumentException.ThrowIfNullOrEmpty(home);
        return new SceneBackups(Path.Combine(home, "cache", FolderName));
    }

    /// <summary>The folder they are kept in, whole.</summary>
    public string Folder { get; }

    /// <summary>
    /// The name of the backup of the scene in <paramref name="file"/>, whose identity is <paramref name="scene"/>:
    /// the identity, or <see cref="Untitled"/> for a scene no file holds. A file with no identity - one outside
    /// the asset root - is named by where it is.
    /// </summary>
    /// <param name="scene">The file's identity, or <see cref="AssetGuid.None"/>.</param>
    /// <param name="file">The scene's file, or null for a scene no file holds.</param>
    public static string KeyOf(AssetGuid scene, string? file) =>
        scene != AssetGuid.None ? scene.ToString()
        : file is not { Length: > 0 } ? Untitled
        : "file-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(file))).AsSpan(0, 8));

    /// <summary>Where the backup named <paramref name="key"/> is kept, whole.</summary>
    public string PathOf(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        return Path.Combine(Folder, key + SceneFile.SceneExtension);
    }

    /// <summary>Whether a backup of the open scene is kept, by this editor or restored from.</summary>
    public bool HasBackup => _written is not null;

    /// <summary>Whether the backup of the open scene holds what it is now: the history at <paramref name="edits"/>.</summary>
    public bool Holds(int edits) => _written is not null && _holds == edits;

    /// <summary>
    /// Whether the open scene is due a backup at <paramref name="now"/>: it has changes no backup holds,
    /// and has had them for <see cref="Every"/>. The clock starts again whenever there is nothing to back up.
    /// </summary>
    /// <param name="mode">When backups are made.</param>
    /// <param name="unsaved">Whether the open scene has unsaved changes.</param>
    /// <param name="edits">The open scene's <see cref="History.Edits"/>.</param>
    /// <param name="now">The time on a clock that only goes forward.</param>
    public bool Due(SceneBackupMode mode, bool unsaved, int edits, TimeSpan now)
    {
        if (mode == SceneBackupMode.Off || !Wanted(unsaved, edits))
        {
            _since = now;
            return false;
        }

        return now - _since >= Every;
    }

    /// <summary>Whether Play is to back the open scene up as it starts: it has changes no backup holds, and backups are made at Play.</summary>
    public bool DueAtPlay(SceneBackupMode mode, bool unsaved, int edits) =>
        mode == SceneBackupMode.EveryTenMinutesAndAtPlay && Wanted(unsaved, edits);

    /// <summary>
    /// Keeps the open scene, captured by <paramref name="capture"/> here and now, as its backup
    /// <paramref name="key"/>, written by the thread pool; the backup this replaces, under another name,
    /// is deleted. A capture that throws is said, and not tried again until the scene changes.
    /// </summary>
    /// <param name="key">Whose backup: see <see cref="KeyOf"/>.</param>
    /// <param name="capture">Captures the open scene, on the thread the world is on; nothing may change what it gives after.</param>
    /// <param name="edits">The <see cref="History.Edits"/> it holds.</param>
    /// <returns>Whether it was captured.</returns>
    public bool Write(string key, Func<SceneDocument> capture, int edits)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(capture);

        SceneDocument document;
        try
        {
            document = capture();
        }
        catch (Exception refused) when (refused is not OutOfMemoryException)
        {
            _refused = edits;
            Said($"the open scene could not be backed up, as it could not be captured: {refused.Message}");
            return false;
        }

        string? before = _written;
        _written = key;
        _holds = edits;
        _refused = null;

        lock (_gate)
        {
            _writing = _writing.ContinueWith(
                _ =>
                {
                    if (before is not null && before != key)
                    {
                        Delete(before);
                    }

                    Keep(key, document);
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }

        return true;
    }

    /// <summary>Whether the open scene has changes neither a backup holds nor a capture was refused at.</summary>
    private bool Wanted(bool unsaved, int edits) => unsaved && !Holds(edits) && _refused != edits;

    /// <summary>
    /// Says the backup of the open scene holds it as it is again, at <paramref name="edits"/>: the world
    /// put back as it was when it held it, as Stop puts it.
    /// </summary>
    public void Holding(int edits)
    {
        if (_written is not null)
        {
            _holds = edits;
        }
    }

    /// <summary>
    /// Deletes the backup of the open scene, its changes saved or let go of, once a write still going
    /// has finished: a save, a scene left without saving, a quit.
    /// </summary>
    public void Forget()
    {
        string? written = _written;
        _written = null;
        _holds = null;
        if (written is not null)
        {
            Finish();
            Delete(written);
        }
    }

    /// <summary>Deletes the backup <paramref name="backup"/>, declined as a scene opens.</summary>
    public void Discard(SceneBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        if (_written == backup.Key)
        {
            _written = null;
            _holds = null;
        }

        Finish();
        Delete(backup.Key);
    }

    /// <summary>Says the open scene was opened from its backup <paramref name="backup"/>, which holds it at <paramref name="edits"/> and is kept until it is saved.</summary>
    public void Restored(SceneBackup backup, int edits)
    {
        ArgumentNullException.ThrowIfNull(backup);
        _written = backup.Key;
        _holds = edits;
    }

    /// <summary>
    /// The backup <paramref name="key"/> of the scene in <paramref name="file"/>, if one is kept that was
    /// written after the file was: what a crash or a hang left. One older than its file is not, as the file
    /// was written over since.
    /// </summary>
    /// <param name="key">Whose: see <see cref="KeyOf"/>.</param>
    /// <param name="file">The scene's file, whole, or null for a scene no file holds.</param>
    public SceneBackup? Of(string key, string? file)
    {
        Finish();
        string path = PathOf(key);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            DateTime written = File.GetLastWriteTimeUtc(path);
            return file is not null && File.Exists(file) && File.GetLastWriteTimeUtc(file) >= written
                ? null
                : new SceneBackup(key, path, written);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            Said($"the backup at {path} cannot be read: {unread.Message}");
            return null;
        }
    }

    /// <summary>Waits for a write still going, <see cref="Patience"/> at most; whether none is left going.</summary>
    public bool Finish()
    {
        Task writing;
        lock (_gate)
        {
            writing = _writing;
        }

        return writing.Wait(Patience);
    }

    /// <summary>Writes a backup, beside it first and then over it. Thread pool.</summary>
    private void Keep(string key, SceneDocument document)
    {
        string path = PathOf(key);
        string beside = path + ".writing";
        try
        {
            Directory.CreateDirectory(Folder);
            using (FileStream file = File.Create(beside))
            {
                SceneJson.Write(document, file);
            }

            File.Move(beside, path, overwrite: true);
            _problem = null;
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            Said($"the open scene could not be backed up to {path}: {unwritten.Message}");
        }
    }

    /// <summary>Deletes a backup, where it is there.</summary>
    private void Delete(string key)
    {
        string path = PathOf(key);
        try
        {
            File.Delete(path);
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            Said($"the backup at {path} could not be deleted: {kept.Message}");
        }
    }

    /// <summary>Logs a problem, once until it changes or goes.</summary>
    private void Said(string problem)
    {
        if (problem != _problem)
        {
            _problem = problem;
            Log.Write(LogSeverity.Warning, "editor", problem);
        }
    }
}
