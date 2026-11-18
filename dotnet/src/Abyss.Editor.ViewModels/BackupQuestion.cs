using System.Globalization;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The question asked as a scene opens with a backup written after its file was — what a crash, or a
/// game that hung the editor as it played, left: restore the backup, or go on without it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Restore</b> opens the backup in place of the file, its changes unsaved, so a save writes them to
/// the file. <b>Open Saved</b> opens the file as it was saved and deletes the backup; for a scene no file
/// holds, it is <b>Discard</b>, which deletes it. See <see cref="SceneBackups"/>.
/// </para>
/// <para><b>Answered once</b>, as <see cref="SaveQuestion"/> is.</para>
/// </remarks>
public sealed class BackupQuestion
{
    private readonly Action<bool> _answered;

    /// <summary>Asks about the backup of one scene.</summary>
    /// <param name="scene">What the scene is called; null for one no file holds.</param>
    /// <param name="written">When the backup was written, in UTC.</param>
    /// <param name="answered">What to do with the answer, true for Restore; called once.</param>
    public BackupQuestion(string? scene, DateTime written, Action<bool> answered)
    {
        ArgumentNullException.ThrowIfNull(answered);

        Scene = scene;
        Written = written;
        _answered = answered;
    }

    /// <summary>What the scene is called; null for one no file holds.</summary>
    public string? Scene { get; }

    /// <summary>When the backup was written, in UTC.</summary>
    public DateTime Written { get; }

    /// <summary>What it is headed.</summary>
    public string Title => "Restore a Backup";

    /// <summary>What it says: <c>Level 1 has a backup from 14:32 with changes that were not saved.</c></summary>
    public string Question => $"{Scene ?? "An untitled scene"} has a backup from {When(Written, DateTime.Now)} with changes that were not saved.";

    /// <summary>What each answer does.</summary>
    public string Detail => Scene is null
        ? "Restore opens it with its changes unsaved. Discard deletes it."
        : "Restore opens it with its changes unsaved. Open Saved opens the scene as it was saved and deletes the backup.";

    /// <summary>What the answer that goes on without the backup is called.</summary>
    public string Decline => Scene is null ? "Discard" : "Open Saved";

    /// <summary>Whether it has been answered.</summary>
    public bool IsAnswered { get; private set; }

    /// <summary>Answers it, and does what the answer says; a second answer does nothing.</summary>
    /// <param name="restore">True to restore the backup, false to go on without it.</param>
    public void Answer(bool restore)
    {
        if (IsAnswered)
        {
            return;
        }

        IsAnswered = true;
        _answered(restore);
    }

    /// <summary>When a backup was written, as it is said: the time for one of today, the day too for one before.</summary>
    /// <param name="written">When, in UTC.</param>
    /// <param name="now">The local time now.</param>
    public static string When(DateTime written, DateTime now)
    {
        DateTime local = written.ToLocalTime();
        return local.Date == now.Date
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("MMM d, HH:mm", CultureInfo.InvariantCulture);
    }
}
