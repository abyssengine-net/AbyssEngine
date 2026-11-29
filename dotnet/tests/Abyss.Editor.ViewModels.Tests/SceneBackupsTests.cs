using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The open scene's unsaved changes backed up into the project's cache: when one is due, what is
/// written and where, what deletes it, which one is found as a scene opens, and the Preferences
/// setting that says when.
/// </summary>
public sealed class SceneBackupsTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-backups-").FullName;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    private static SceneDocument Named(string name) =>
        SceneJson.Read(new MemoryStream(Encoding.UTF8.GetBytes($$"""{ "abyssScene": 1, "assets": [], "entities": [ { "name": "{{name}}", "transform": {} } ] }""")));

    private static FieldChange Moved(double before, double after) =>
        new(
            new FieldEdit(1, new ComponentId(7), 16, FieldKind.F32, before),
            new FieldEdit(1, new ComponentId(7), 16, FieldKind.F32, after),
            "Transform.translation.x");

    /// <summary>
    /// Nothing is due while the scene is saved, nor while what it is now is held by a backup; changes
    /// no backup holds are due once they have gone ten minutes without one, the clock starting again
    /// whenever there was nothing to back up. Off never is, and only Every 10 Minutes and at Play backs
    /// up at Play.
    /// </summary>
    [Fact]
    public void ABackupIsDueOnceChangesHaveGoneTenMinutesWithoutOne()
    {
        var backups = new SceneBackups(_folder);
        TimeSpan minutes(double count) => TimeSpan.FromMinutes(count);
        const SceneBackupMode timed = SceneBackupMode.EveryTenMinutes;

        Assert.False(backups.Due(timed, unsaved: false, 0, minutes(0)));
        Assert.False(backups.Due(timed, unsaved: false, 0, minutes(30)));

        // Changed at 30: due ten minutes after, not before.
        Assert.False(backups.Due(timed, unsaved: true, 1, minutes(30.1)));
        Assert.False(backups.Due(timed, unsaved: true, 1, minutes(39.9)));
        Assert.True(backups.Due(timed, unsaved: true, 1, minutes(40)));
        Assert.True(backups.Write("scene", () => Named("A"), 1));

        // Held: nothing to do until it changes again, and then ten minutes from the last time there was not.
        Assert.False(backups.Due(timed, unsaved: true, 1, minutes(55)));
        Assert.False(backups.Due(timed, unsaved: true, 2, minutes(64.9)));
        Assert.True(backups.Due(timed, unsaved: true, 2, minutes(65)));

        Assert.False(backups.Due(SceneBackupMode.Off, unsaved: true, 3, minutes(500)));
        Assert.False(backups.DueAtPlay(timed, unsaved: true, 3));
        Assert.False(backups.DueAtPlay(SceneBackupMode.Off, unsaved: true, 3));
        Assert.True(backups.DueAtPlay(SceneBackupMode.EveryTenMinutesAndAtPlay, unsaved: true, 3));
        Assert.False(backups.DueAtPlay(SceneBackupMode.EveryTenMinutesAndAtPlay, unsaved: false, 3));
        Assert.False(backups.DueAtPlay(SceneBackupMode.EveryTenMinutesAndAtPlay, unsaved: true, 1));
        Assert.True(backups.Finish());
    }

    /// <summary>
    /// A backup is an ordinary scene file at <c>&lt;key&gt;.scene</c>, holding what was captured, with no
    /// file left beside it; one under another name replaces it and deletes it; Forget deletes the backup
    /// of the open scene, and Discard the one it is given.
    /// </summary>
    [Fact]
    public void ABackupIsASceneFileTheNextReplacesAndASaveDeletes()
    {
        var backups = new SceneBackups(Path.Combine(_folder, "cache", "backups"));
        Assert.Equal(Path.Combine(_folder, "cache", "backups", "level.scene"), backups.PathOf("level"));
        Assert.Equal(backups.Folder, SceneBackups.InProject(_folder).Folder);

        Assert.True(backups.Write("level", () => Named("Hero"), 4));
        Assert.True(backups.Finish());
        Assert.True(backups.HasBackup);
        Assert.True(backups.Holds(4));
        Assert.False(backups.Holds(5));
        Assert.Equal("Hero", Assert.Single(SceneFile.Read(backups.PathOf("level")).Entities).Name);
        Assert.Equal([backups.PathOf("level")], Directory.GetFiles(backups.Folder));

        // Saved under another name: the one it replaces goes.
        Assert.True(backups.Write("renamed", () => Named("Villain"), 5));
        Assert.True(backups.Finish());
        Assert.Equal([backups.PathOf("renamed")], Directory.GetFiles(backups.Folder));
        Assert.Equal("Villain", Assert.Single(SceneFile.Read(backups.PathOf("renamed")).Entities).Name);

        backups.Forget();
        Assert.False(backups.HasBackup);
        Assert.Empty(Directory.GetFiles(backups.Folder));

        // Put back as it was, the backup holds it again; with none, there is nothing to hold it.
        backups.Write("level", () => Named("Hero"), 6);
        backups.Holding(9);
        Assert.True(backups.Holds(9));
        SceneBackup found = Assert.IsType<SceneBackup>(backups.Of("level", null));
        backups.Discard(found);
        Assert.False(File.Exists(found.Path));
        Assert.False(backups.HasBackup);
        backups.Holding(10);
        Assert.False(backups.Holds(10));
    }

    /// <summary>
    /// A capture that throws writes nothing, is said, and is not tried again until the scene changes;
    /// a backup already kept stays.
    /// </summary>
    [Fact]
    public void ACaptureThatThrowsIsNotTriedAgainUntilTheSceneChanges()
    {
        var backups = new SceneBackups(_folder);
        Assert.True(backups.Write("scene", () => Named("Kept"), 1));
        Assert.True(backups.Finish());

        Assert.False(backups.Write("scene", () => throw new InvalidOperationException("the world is busy"), 2));
        Assert.False(backups.Due(SceneBackupMode.EveryTenMinutes, unsaved: true, 2, TimeSpan.FromHours(5)));
        Assert.False(backups.DueAtPlay(SceneBackupMode.EveryTenMinutesAndAtPlay, unsaved: true, 2));
        Assert.True(backups.DueAtPlay(SceneBackupMode.EveryTenMinutesAndAtPlay, unsaved: true, 3));
        Assert.Equal("Kept", Assert.Single(SceneFile.Read(backups.PathOf("scene")).Entities).Name);
    }

    /// <summary>
    /// A backup is found for its scene where it was written after the scene's file, and for a scene no file
    /// holds whenever it is there; not once the file was written over since, nor where there is none.
    /// </summary>
    [Fact]
    public void ABackupIsFoundOnlyWhereItIsNewerThanItsFile()
    {
        var backups = new SceneBackups(Path.Combine(_folder, "backups"));
        string file = Path.Combine(_folder, "level.scene");
        File.WriteAllText(file, "{}");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(-5));

        Assert.Null(backups.Of("level", file));
        backups.Write("level", () => Named("Hero"), 1);
        SceneBackup found = Assert.IsType<SceneBackup>(backups.Of("level", file));
        Assert.Equal(("level", backups.PathOf("level")), (found.Key, found.Path));
        Assert.True(found.Written > File.GetLastWriteTimeUtc(file));

        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(5));
        Assert.Null(backups.Of("level", file));

        backups.Write(SceneBackups.Untitled, () => Named("Draft"), 2);
        Assert.NotNull(backups.Of(SceneBackups.Untitled, null));
        Assert.False(File.Exists(backups.PathOf("level")));
    }

    /// <summary>
    /// A scene's backup is named by its file's identity, one no file holds is untitled, and one with no
    /// identity by where its file is: the same file the same name, another file another.
    /// </summary>
    [Fact]
    public void ABackupIsNamedByItsScenesIdentity()
    {
        AssetGuid id = AssetGuid.Parse("0123456789abcdef0123456789abcdef");
        Assert.Equal("0123456789abcdef0123456789abcdef", SceneBackups.KeyOf(id, "anything.scene"));
        Assert.Equal(SceneBackups.Untitled, SceneBackups.KeyOf(AssetGuid.None, null));

        string one = SceneBackups.KeyOf(AssetGuid.None, Path.Combine(_folder, "one.scene"));
        Assert.StartsWith("file-", one, StringComparison.Ordinal);
        Assert.Equal(21, one.Length);
        Assert.Equal(one, SceneBackups.KeyOf(AssetGuid.None, Path.Combine(_folder, ".", "one.scene")));
        Assert.NotEqual(one, SceneBackups.KeyOf(AssetGuid.None, Path.Combine(_folder, "two.scene")));
    }

    /// <summary>
    /// Every 10 Minutes and at Play unless a person says otherwise, said in the preferences' file only
    /// once it is not, and read back; a word the editor does not know is the default.
    /// </summary>
    [Fact]
    public void PreferencesSayWhenScenesAreBackedUp()
    {
        string file = Path.Combine(_folder, "editor.json");
        var preferences = new EditorPreferences(file);
        Assert.Equal(SceneBackupMode.EveryTenMinutesAndAtPlay, preferences.Backups);

        preferences.SetBackups(SceneBackupMode.Off);
        Assert.Contains("\"sceneBackups\": \"off\"", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Equal(SceneBackupMode.Off, new EditorPreferences(file).Backups);

        preferences.SetBackups(SceneBackupMode.EveryTenMinutes);
        Assert.Contains("\"sceneBackups\": \"everyTenMinutes\"", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Equal(SceneBackupMode.EveryTenMinutes, new EditorPreferences(file).Backups);

        preferences.SetBackups(SceneBackupMode.EveryTenMinutesAndAtPlay);
        Assert.DoesNotContain("sceneBackups", File.ReadAllText(file), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => preferences.SetBackups((SceneBackupMode)7));

        File.WriteAllText(file, """{ "abyssEditor": 1, "sceneBackups": "hourly" }""");
        Assert.Equal(SceneBackupMode.EveryTenMinutesAndAtPlay, new EditorPreferences(file).Backups);
    }

    /// <summary>
    /// The history's count of edits rises with each change made, folded into the last, undone, done
    /// again, gone back to and marked, and with nothing else: a save leaves it.
    /// </summary>
    [Fact]
    public void TheHistoryCountsEveryEditAndNothingElse()
    {
        var history = new History();
        int last = history.Edits;
        void Rose()
        {
            Assert.True(history.Edits > last, "the count did not rise");
            last = history.Edits;
        }

        History.Bookmark start = history.Mark();
        history.Record(Moved(0, 1));
        Rose();
        history.Hold(5);
        history.Record(Moved(1, 2));
        Assert.Equal(1, history.Count);
        Rose();
        history.Hold(0);
        history.Saved();
        Assert.Equal(last, history.Edits);
        history.Undo.Execute();
        Rose();
        history.Redo.Execute();
        Rose();
        history.MarkUnsaved();
        Rose();
        history.MarkUnsaved();
        Rose();
        history.ReturnTo(start);
        Rose();
    }

    /// <summary>
    /// The question names the scene and when its backup was written; Restore and Open Saved each do
    /// theirs once and take it down, a second question is not asked over the first, and one about a
    /// scene no file holds declines with Discard.
    /// </summary>
    [Fact]
    public void ABackupIsAskedAboutAndAnsweredOnce()
    {
        var editor = new EditorViewModel(new Nowhere());
        DateTime written = DateTime.Now.Date.AddHours(14).AddMinutes(32).ToUniversalTime();
        int restored = 0;
        int declined = 0;

        Assert.True(editor.Questions.AskBackup("Level 1", written, () => restored++, () => declined++));
        BackupQuestion question = Assert.IsType<BackupQuestion>(editor.Questions.BackupQuestion);
        Assert.Equal(("Restore a Backup", "Level 1 has a backup from 14:32 with changes that were not saved.", "Open Saved"), (question.Title, question.Question, question.Decline));
        Assert.Contains("Open Saved opens the scene as it was saved and deletes the backup", question.Detail, StringComparison.Ordinal);
        Assert.False(editor.Questions.AskBackup("Level 2", written, () => restored++, () => declined++));
        Assert.Same(question, editor.Questions.BackupQuestion);

        question.Answer(false);
        question.Answer(true);
        Assert.Equal((0, 1), (restored, declined));
        Assert.Null(editor.Questions.BackupQuestion);

        Assert.True(editor.Questions.AskBackup(null, written.AddDays(-2), () => restored++, () => declined++));
        question = editor.Questions.BackupQuestion!;
        Assert.Equal("Discard", question.Decline);
        Assert.StartsWith("An untitled scene has a backup from ", question.Question, StringComparison.Ordinal);
        Assert.Contains(written.AddDays(-2).ToLocalTime().ToString("MMM d, ", System.Globalization.CultureInfo.InvariantCulture), question.Question, StringComparison.Ordinal);
        question.Answer(true);
        Assert.Equal((1, 1), (restored, declined));
    }

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
