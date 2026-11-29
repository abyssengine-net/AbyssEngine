using System.Text;
using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A scene opened with a backup a crash or a hang left: Restore opens the backup as the scene, its
/// changes unsaved and the backup kept until a save; Open Saved opens the file and deletes it. A scene
/// left without saving is not asked about as it opens again, and a scene no file held is offered as the
/// editor starts.
/// </summary>
public sealed class SceneBackupTests : IDisposable
{
    private const string Kept = """{ "abyssScene": 1, "assets": [], "entities": [ { "name": "Kept", "transform": {} } ] }""";
    private const string Added = """{ "abyssScene": 1, "assets": [], "entities": [ { "name": "Added", "transform": {} } ] }""";

    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-scene-backup-").FullName;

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

    private string Backups => Path.Combine(_folder, "cache", "backups");

    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(-5));
        return path;
    }

    private static SceneDocument Document(string text) => SceneJson.Read(new MemoryStream(Encoding.UTF8.GetBytes(text)));

    private static World Headless() => World.Create(new WorldSetup { Assets = new AssetSetup() });

    private static List<string> Names(World world, Scene scene) =>
        [.. world.EntitiesIn(scene.Id).Select(entity => world.EntityName(entity) ?? string.Empty).Order(StringComparer.Ordinal)];

    /// <summary>
    /// Opens <paramref name="file"/> in an editor, adds an entity to it as an edit, and backs it up, as a
    /// timer or Play does; then the editor goes, as in a crash, and leaves the backup.
    /// </summary>
    private string Crashed(string file)
    {
        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var backups = new SceneBackups(Backups);
        Program.OpenBackedUp(new Nowhere(), editor, scene, new Notice(), backups, file, _ => { }, () => { });
        Assert.Null(editor.Questions.BackupQuestion);

        scene.Make(Document(Added));
        editor.History.MarkUnsaved();
        string key = Program.BackupKey(editor, file);
        Assert.True(backups.Write(key, scene.Capture, editor.History.Edits));
        Assert.True(backups.Finish());
        return backups.PathOf(key);
    }

    /// <summary>
    /// The backup a crash left is asked about before anything opens; Restore opens what it holds as the
    /// scene in its file, with its changes unsaved, and keeps it until they are saved.
    /// </summary>
    [Fact]
    public void RestoreOpensTheBackupAsTheSceneWithItsChangesUnsaved()
    {
        string file = Write("level.scene", Kept);
        string backup = Crashed(file);
        Assert.True(File.Exists(backup));

        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var backups = new SceneBackups(Backups);
        var later = new Later();
        var notice = new Notice();
        string? open = null;

        Program.OpenBackedUp(later, editor, scene, notice, backups, file, path => open = path, () => open = null);
        BackupQuestion question = Assert.IsType<BackupQuestion>(editor.Questions.BackupQuestion);
        Assert.Equal(("level", "Open Saved"), (question.Scene, question.Decline));
        Assert.Null(open);
        Assert.Empty(Names(world, scene));

        question.Answer(restore: true);
        later.Run(world);
        Assert.Equal(file, open);
        Assert.Equal(["Added", "Kept"], Names(world, scene));
        Assert.True(editor.History.Unsaved);
        Assert.Contains("restored level.scene from its backup", notice.Over(string.Empty), StringComparison.Ordinal);

        // Kept until a save, and holding the scene as it is.
        Assert.True(File.Exists(backup));
        Assert.True(backups.Holds(editor.History.Edits));
        Assert.False(backups.Due(SceneBackupMode.EveryTenMinutes, editor.History.Unsaved, editor.History.Edits, TimeSpan.FromHours(1)));
        backups.Forget();
        Assert.False(File.Exists(backup));
    }

    /// <summary>Open Saved opens the scene as its file has it, and deletes the backup.</summary>
    [Fact]
    public void OpenSavedOpensTheFileAndDeletesTheBackup()
    {
        string file = Write("level.scene", Kept);
        string backup = Crashed(file);

        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var later = new Later();
        string? open = null;

        Program.OpenBackedUp(later, editor, scene, new Notice(), new SceneBackups(Backups), file, path => open = path, () => open = null);
        editor.Questions.BackupQuestion!.Answer(restore: false);
        later.Run(world);
        Assert.Equal(file, open);
        Assert.Equal(["Kept"], Names(world, scene));
        Assert.False(editor.History.Unsaved);
        Assert.False(File.Exists(backup));
    }

    /// <summary>
    /// A scene whose changes were let go of, Don't Save answered as another opens, has its backup deleted
    /// first: opened again, it is not asked about, and opens as saved.
    /// </summary>
    [Fact]
    public void ASceneLeftWithoutSavingIsNotAskedAboutAsItOpensAgain()
    {
        string file = Write("level.scene", Kept);
        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var backups = new SceneBackups(Backups);
        Program.OpenBackedUp(new Nowhere(), editor, scene, new Notice(), backups, file, _ => { }, () => { });
        scene.Make(Document(Added));
        editor.History.MarkUnsaved();
        string key = Program.BackupKey(editor, file);
        Assert.True(backups.Write(key, scene.Capture, editor.History.Edits));

        Program.OpenBackedUp(new Nowhere(), editor, scene, new Notice(), backups, file, _ => { }, () => { });
        Assert.Null(editor.Questions.BackupQuestion);
        Assert.Equal(["Kept"], Names(world, scene));
        Assert.False(File.Exists(backups.PathOf(key)));
        Assert.False(backups.HasBackup);
    }

    /// <summary>
    /// A scene no file held, backed up, is offered as the editor starts: Restore opens it as a scene no
    /// file holds, its changes unsaved, and Discard deletes it, leaving what is open.
    /// </summary>
    [Fact]
    public void AnUntitledScenesBackupIsOfferedAsTheEditorStarts()
    {
        var backups = new SceneBackups(Backups);
        Assert.True(backups.Write(SceneBackups.Untitled, () => Document(Added), 1));
        Assert.True(backups.Finish());

        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var later = new Later();
        string file = Write("level.scene", Kept);
        bool untitled = false;
        Program.OpenBackedUp(later, editor, scene, new Notice(), new SceneBackups(Backups), file, _ => { }, () => { });
        Assert.Equal(["Kept"], Names(world, scene));

        var starting = new SceneBackups(Backups);
        Program.OfferUntitled(later, editor, scene, new Notice(), starting, () => untitled = true);
        BackupQuestion question = Assert.IsType<BackupQuestion>(editor.Questions.BackupQuestion);
        Assert.Equal((null, "Discard"), (question.Scene, question.Decline));

        // Not asked twice over.
        Program.OfferUntitled(later, editor, scene, new Notice(), starting, () => untitled = true);
        Assert.Same(question, editor.Questions.BackupQuestion);

        question.Answer(restore: true);
        later.Run(world);
        Assert.True(untitled);
        Assert.Equal(["Added"], Names(world, scene));
        Assert.True(editor.History.Unsaved);
        Assert.True(starting.HasBackup);

        // Declined, it is deleted, and what is open stays.
        Program.OfferUntitled(later, editor, scene, new Notice(), new SceneBackups(Backups), () => untitled = true);
        editor.Questions.BackupQuestion!.Answer(restore: false);
        later.Run(world);
        Assert.Equal(["Added"], Names(world, scene));
        Assert.False(File.Exists(starting.PathOf(SceneBackups.Untitled)));
        Program.OfferUntitled(later, editor, scene, new Notice(), new SceneBackups(Backups), () => untitled = true);
        Assert.Null(editor.Questions.BackupQuestion);
    }

    /// <summary>A backup that cannot be read is said and left where it is, and the scene opens as saved.</summary>
    [Fact]
    public void ABackupThatCannotBeReadOpensTheFileAndIsLeft()
    {
        string file = Write("level.scene", Kept);
        string backup = Crashed(file);
        File.WriteAllText(backup, "not a scene");

        using World world = Headless();
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var later = new Later();
        var notice = new Notice();
        LogReader reader = LogReader.FromNow();
        Program.OpenBackedUp(later, editor, scene, notice, new SceneBackups(Backups), file, _ => { }, () => { });
        editor.Questions.BackupQuestion!.Answer(restore: true);
        later.Run(world);
        List<LogEntry> said = [];
        reader.Read(said);
        Assert.Equal(["Kept"], Names(world, scene));
        Assert.False(editor.History.Unsaved);
        Assert.True(File.Exists(backup));
        Assert.Contains("the backup of level.scene could not be read", string.Join('\n', said.Select(entry => entry.Message)), StringComparison.Ordinal);
    }

    /// <summary>Nothing to post to.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
            // Nothing under test is posted.
        }
    }

    /// <summary>What is posted, run when the test says, as the engine's frame runs it after the question is drawn.</summary>
    private sealed class Later : IEngineGateway
    {
        private readonly List<Action<World>> _posted = [];

        public void Post(Action<World> work) => _posted.Add(work);

        public void Run(World world)
        {
            List<Action<World>> posted = [.. _posted];
            _posted.Clear();
            foreach (Action<World> work in posted)
            {
                work(world);
            }
        }
    }
}
