using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Inspector and the Project panel locked: the Inspector goes on showing what it shows while other things are
/// picked, and shows the last of them as it is unlocked; the Project panel stays in its folder while a file elsewhere
/// is shown from a slot.
/// </summary>
public sealed class PanelLockTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"abyss-lock-{Guid.NewGuid():N}", "assets");

    public PanelLockTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "textures"));
        Directory.CreateDirectory(Path.Combine(_root, "models"));
        File.WriteAllBytes(Path.Combine(_root, "textures", "checker.png"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(_root, "textures", "bricks.png"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_root, "models", "pyramid.gltf"), "not really a model");
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_root)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Locked on an entity, the Inspector goes on showing it while another entity, and then a file, is picked, each
    /// picked in its own panel; unlocked, it shows the file, the last picked.
    /// </summary>
    [Fact]
    public void ALockedInspectorKeepsItsEntity_AndShowsTheLastPickAsItIsUnlocked()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Pair(1, 0));
        ulong cube = editor.Hierarchy.Entities[0].Id;
        ulong light = editor.Hierarchy.Entities[1].Id;
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];
        editor.Apply(Pair(2, cube));
        editor.Inspector.IsLocked = true;

        editor.Hierarchy.Selected = editor.Hierarchy.Entities[1];
        Assert.Equal(light, editor.Hierarchy.SelectedId);
        Assert.Equal(cube, editor.Inspector.Entity);
        editor.Apply(Pair(3, cube));
        Assert.NotEmpty(editor.Inspector.Components);

        editor.Project.Selected = Entry(editor, "textures/checker.png");
        Assert.Equal(0ul, editor.Hierarchy.SelectedId);
        Assert.Equal(cube, editor.Inspector.Entity);
        Assert.False(editor.Inspector.HasFile);

        editor.Inspector.IsLocked = false;
        Assert.Equal(0ul, editor.Inspector.Entity);
        Assert.Equal("textures/checker.png", editor.Inspector.Import?.Path);
    }

    /// <summary>Locked on a file, the Inspector goes on showing it while an entity is picked; unlocked, it shows the entity.</summary>
    [Fact]
    public void ALockedInspectorKeepsItsFile_AndShowsTheEntityPickedAsItIsUnlocked()
    {
        EditorViewModel editor = Editor();
        editor.Apply(Pair(1, 0));
        editor.Project.Selected = Entry(editor, "textures/checker.png");
        editor.Inspector.IsLocked = true;

        editor.Hierarchy.Selected = editor.Hierarchy.Entities[1];
        editor.Project.Selected = Entry(editor, "textures/bricks.png");
        editor.Hierarchy.Selected = editor.Hierarchy.Entities[0];
        Assert.Equal("textures/checker.png", editor.Inspector.Import?.Path);

        editor.Inspector.IsLocked = false;
        Assert.False(editor.Inspector.HasFile);
        Assert.Equal(editor.Hierarchy.Entities[0].Id, editor.Inspector.Entity);
    }

    /// <summary>
    /// The entity a locked Inspector is held on deleted while another is picked: the capture finds it gone, the lock
    /// comes off, and the Inspector shows what is picked.
    /// </summary>
    [Fact]
    public void ALockedInspectorLetsGoOfAnEntityThatIsGone()
    {
        using World world = World.Create();
        var editor = new EditorViewModel(new Immediately(world));
        ulong held = Spawned(world, "Held");
        ulong other = Spawned(world, "Other");
        editor.Refresh();
        editor.Show();

        editor.Hierarchy.Selected = editor.Hierarchy.Entities.Single(row => row.Id == held);
        editor.Show();
        editor.Inspector.IsLocked = true;
        editor.Hierarchy.Selected = editor.Hierarchy.Entities.Single(row => row.Id == other);
        editor.Refresh();
        editor.Show();
        Assert.Equal((true, held), (editor.Inspector.IsLocked, editor.Inspector.Entity));

        CommandBuffer gone = world.CreateCommandBuffer();
        gone.Despawn(held);
        world.Apply(gone);
        editor.Refresh();
        editor.Show();

        Assert.False(editor.Inspector.IsLocked);
        Assert.Equal(other, editor.Inspector.Entity);
    }

    /// <summary>
    /// Locked, the Project panel stays in its folder: a slot's click on a file elsewhere shows nothing, one on a file
    /// in it marks it, and a double-click picks a file elsewhere where it is; unlocked, a click opens the file's folder.
    /// </summary>
    [Fact]
    public void ALockedProjectPanelStaysInItsFolder()
    {
        EditorViewModel editor = Editor();
        ProjectViewModel project = editor.Project;
        FolderViewModel models = project.FolderAt("assets/models")!;
        project.OpenFolder(models);
        project.IsLocked = true;

        Assert.False(project.Ping("textures/checker.png"));
        Assert.Same(models, project.Open);
        Assert.Null(project.Pinged);

        Assert.True(project.Ping("models/pyramid.gltf"));
        Assert.Equal("models/pyramid.gltf", (project.Pinged as AssetEntryViewModel)?.AssetPath);

        Assert.True(project.Locate("textures/checker.png"));
        Assert.Same(models, project.Open);
        Assert.Equal("textures/checker.png", project.Selected?.AssetPath);
        Assert.Equal("textures/checker.png", editor.Inspector.Import?.Path);

        project.IsLocked = false;
        Assert.True(project.Ping("textures/bricks.png"));
        Assert.Equal("assets/textures", project.Open.Path);
    }

    private EditorViewModel Editor()
    {
        var editor = new EditorViewModel(new Nowhere());
        editor.Project.Scan(_root, AssetDatabase.Open(_root));
        return editor;
    }

    private static AssetEntryViewModel Entry(EditorViewModel editor, string path) =>
        editor.Project.Entries.First(entry => entry.AssetPath == path);

    /// <summary>A capture of two named entities, one of which carries a component.</summary>
    private static InspectionSnapshot Pair(long sequence, ulong selected) =>
        Snapshots.Of(
            sequence,
            [Snapshots.Named(1, "Cube"), Snapshots.Named(2, "Light")],
            selected,
            selected == 0 ? [] : [Snapshots.Described(7, "Transform", 12, Snapshots.Field("x", 0, 1))]);

    private static ulong Spawned(World world, string name)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        world.SetEntityName(entity, name);
        return entity;
    }

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    private sealed class Nowhere : IEngineGateway
    {
        public void Post(Action<World> work)
        {
        }
    }
}
