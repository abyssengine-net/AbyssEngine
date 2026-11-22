using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A scene's file opened in place of the open scene: one the editor does not read changes nothing,
/// so a save after writes what was open where it was; one that cannot be built once the open scene
/// has gone leaves a scene no file holds, which a save asks where to write.
/// </summary>
public sealed class SceneOpeningTests : IDisposable
{
    private const string Kept = """{ "abyssScene": 14, "assets": [], "entities": [ { "name": "Kept", "transform": {} } ] }""";

    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-scene-opening-").FullName;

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

    private string Write(string name, string text)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private static IEnumerable<string> Names(World world, Scene scene) =>
        world.EntitiesIn(scene.Id).Select(entity => world.EntityName(entity) ?? string.Empty);

    /// <summary>
    /// A scene's file of a version the editor does not read, and one that is no scene at all: each
    /// said, and the open scene, the file it is saved to and its history left as they were.
    /// </summary>
    [Fact]
    public void AFileTheEditorDoesNotReadLeavesTheOpenSceneAsItWas()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var notice = new Notice();
        string kept = Write("kept.scene", Kept);
        string? open = null;
        bool emptied = false;

        Program.OpenRead(editor, scene, notice, kept, path => open = path, () => emptied = true);
        Assert.Equal(kept, open);
        Assert.Equal(["Kept"], Names(world, scene));
        SceneId was = scene.Id;
        editor.History.Record(new AddComponentChange(1, "Transform", new AddedComponents()));

        foreach (string refused in new[] { Write("newer.scene", """{ "abyssScene": 999, "entities": [] }"""), Write("broken.scene", "not a scene") })
        {
            Program.OpenRead(editor, scene, notice, refused, path => open = path, () => emptied = true);
            Assert.Equal(kept, open);
            Assert.False(emptied);
            Assert.Equal(was, scene.Id);
            Assert.Equal(["Kept"], Names(world, scene));
            Assert.Equal(1, editor.History.Count);
            Assert.Contains("could not be opened", notice.Over(string.Empty), StringComparison.Ordinal);

            Assert.Throws<SceneFormatException>(() => scene.Open(refused));
            Assert.Equal(["Kept"], Names(world, scene));
        }
    }

    /// <summary>
    /// A scene read that cannot be built, once the open scene has gone: what is open is an empty scene
    /// no file holds, which is said, and the file that was open is not where a save would write it.
    /// </summary>
    [Fact]
    public void ASceneThatCannotBeBuiltLeavesOneNoFileHolds()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        var notice = new Notice();
        string kept = Write("kept.scene", Kept);
        string? open = null;
        Program.OpenRead(editor, scene, notice, kept, path => open = path, () => open = null);
        Assert.Equal(kept, open);

        Program.OpenSceneDocument(editor, scene, notice, new SceneDocument { Version = 999 }, Write("other.scene", Kept), path => open = path, () => open = null);
        Assert.Null(open);
        Assert.Empty(Names(world, scene));
        Assert.Contains("an empty scene is open", notice.Over(string.Empty), StringComparison.Ordinal);
    }

    /// <summary>
    /// The open scene's file is as the editor has it once opened or saved; written since by something
    /// else it has changed, until the editor says it knows it; a scene no file holds never has.
    /// </summary>
    [Fact]
    public void TheOpenScenesFileWrittenByAnythingElseHasChangedOnDisk()
    {
        using World world = World.Create(new WorldSetup { Assets = new AssetSetup() });
        var scene = new Scene(world);
        var editor = new EditorViewModel(new Nowhere());
        string kept = Write("kept.scene", Kept);
        File.SetLastWriteTimeUtc(kept, DateTime.UtcNow.AddMinutes(-5));

        Program.OpenRead(editor, scene, new Notice(), kept, _ => { }, () => { });
        Assert.False(scene.ChangedOnDisk(kept));

        // A pull writes it.
        File.WriteAllText(kept, Kept.Replace("Kept", "Pulled", StringComparison.Ordinal));
        Assert.True(scene.ChangedOnDisk(kept));
        scene.Know(kept);
        Assert.False(scene.ChangedOnDisk(kept));

        // The editor's own save is no change.
        File.SetLastWriteTimeUtc(kept, DateTime.UtcNow.AddMinutes(-1));
        Assert.True(scene.ChangedOnDisk(kept));
        scene.Save(kept);
        Assert.False(scene.ChangedOnDisk(kept));

        scene.New(new SceneDocument());
        File.WriteAllText(kept, Kept);
        Assert.False(scene.ChangedOnDisk(kept));
    }

    /// <summary>Nothing to post to: opening a scene posts nothing.</summary>
    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
            // Nothing under test is posted.
        }
    }
}
