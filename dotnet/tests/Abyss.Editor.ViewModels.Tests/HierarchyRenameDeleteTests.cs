using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Renaming and deleting in the hierarchy: a row renamed where it is, on F2 or from its menu, and a
/// new entity named as it arrives, its row ready to be renamed; and an entity deleted with
/// everything under it, one Ctrl+Z putting all of it back.
/// </summary>
public sealed class HierarchyRenameDeleteTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>What a prefab supplied inside an instance carries, as a load puts it on.</summary>
    private static readonly string[] Supplied = ["PrefabPart", "Transform"];

    /// <summary>Light and Grid with nothing above them, two entities under Grid, one nothing named, and an instance of a prefab.</summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Point Light"),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(3, 2, "Cube"),
            Snapshots.Child(4, 2),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Carrying(6, "Shade", Supplied, 5),
        ]));
        return hierarchy;
    }

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    /// <summary>
    /// A rename starts from the row's name, all of it, or from nothing for an entity with none, and
    /// picks the row; Enter gives what was typed, without the spaces around it, as one change.
    /// Escape gives nothing, nor does the name it had, and nothing typed takes the name away.
    /// </summary>
    [Fact]
    public void ARowIsRenamedWhereItIs()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;
        int started = 0;
        hierarchy.Edits.RenameStarted += () => started++;

        hierarchy.Selected = Row(hierarchy, 2);
        Assert.True(hierarchy.Edits.BeginRename());
        Assert.Same(Row(hierarchy, 2), hierarchy.Edits.Renaming);
        Assert.Equal("Grid", hierarchy.Edits.RenameText);
        Assert.Equal(1, started);

        hierarchy.Edits.RenameText = "  Floor ";
        Assert.True(hierarchy.Edits.EndRename(true));
        Assert.Null(hierarchy.Edits.Renaming);
        Assert.Equal(1, started);
        NameChange renamed = Assert.IsType<NameChange>(Assert.Single(changes));
        Assert.Equal((2UL, "Grid", "Floor"), (renamed.Entity, renamed.Before, renamed.After));

        Assert.True(hierarchy.Edits.BeginRename(Row(hierarchy, 4)));
        Assert.Equal(4UL, hierarchy.SelectedId);
        Assert.Equal(string.Empty, hierarchy.Edits.RenameText);
        hierarchy.Edits.RenameText = "Wheel";
        Assert.False(hierarchy.Edits.EndRename(false), "Escape");

        hierarchy.Edits.BeginRename(Row(hierarchy, 4));
        Assert.False(hierarchy.Edits.EndRename(true), "nothing, as it had");

        hierarchy.Edits.BeginRename(Row(hierarchy, 1));
        Assert.False(hierarchy.Edits.EndRename(true), "the name it had");

        hierarchy.Edits.BeginRename(Row(hierarchy, 1));
        hierarchy.Edits.RenameText = " ";
        Assert.True(hierarchy.Edits.EndRename(true));
        Assert.Equal(new NameChange(1, "Point Light", null), changes[^1]);
        Assert.Equal(2, changes.Count);
    }

    /// <summary>
    /// Only a row on screen is renamed; one begun while another is typed gives the other as typed;
    /// and one whose entity goes ends with nothing given.
    /// </summary>
    [Fact]
    public void ARenameIsOfARowOnScreen()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.False(hierarchy.Edits.BeginRename(), "nothing picked");
        EntityViewModel cube = Row(hierarchy, 3);
        Row(hierarchy, 2).IsExpanded = false;
        Assert.False(hierarchy.Edits.BeginRename(cube), "under a closed parent");
        Assert.Null(hierarchy.Edits.Renaming);

        hierarchy.Edits.BeginRename(Row(hierarchy, 1));
        hierarchy.Edits.RenameText = "Sun";
        hierarchy.Edits.BeginRename(Row(hierarchy, 5));
        Assert.Equal(new NameChange(1, "Point Light", "Sun"), Assert.Single(changes));
        Assert.Same(Row(hierarchy, 5), hierarchy.Edits.Renaming);

        hierarchy.Edits.RenameText = "Lantern";
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Named(1, "Point Light"), Snapshots.Named(2, "Grid")]));
        Assert.Null(hierarchy.Edits.Renaming);
        Assert.False(hierarchy.Edits.EndRename(true));
        Assert.Single(changes);
    }

    /// <summary>
    /// Nothing of the engine's own is deleted, nor what a prefab put in an instance, and each says
    /// why; the instance itself is, as one change, named for its row, kept under a number of its
    /// own.
    /// </summary>
    [Fact]
    public void WhatCannotBeDeletedSaysWhy()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Engine(9), Snapshots.Carrying(5, "Lamp", Instanced), Snapshots.Carrying(6, "Shade", Supplied, 5)]));
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.Contains("engine", hierarchy.Edits.WhyNotDeleted(Row(hierarchy, 9)), StringComparison.Ordinal);
        Assert.Contains("instance of a prefab, Lamp", hierarchy.Edits.WhyNotDeleted(Row(hierarchy, 6)), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.Delete(Row(hierarchy, 9)));
        Assert.False(hierarchy.Edits.Delete(Row(hierarchy, 6)));
        Assert.Empty(changes);

        Assert.Null(hierarchy.Edits.WhyNotDeleted(Row(hierarchy, 5)));
        Assert.True(hierarchy.Edits.Delete(Row(hierarchy, 5)));
        hierarchy.Selected = Row(hierarchy, 9);
        Assert.False(hierarchy.Edits.Delete());

        DeleteChange deleted = Assert.IsType<DeleteChange>(Assert.Single(changes));
        Assert.Equal((5UL, "Lamp", "delete Lamp"), (deleted.Entity, deleted.Title, deleted.Name));
        Assert.NotEqual(0UL, deleted.Token);
    }

    /// <summary>
    /// Delete takes the picked row on screen, and lets go of what is picked if it goes, under it
    /// included, and of a name being typed there; each delete is kept under a number of its own.
    /// </summary>
    [Fact]
    public void ADeleteLetsGoOfWhatGoesWithIt()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.False(hierarchy.Edits.Delete(), "nothing picked");

        hierarchy.Edits.BeginRename(Row(hierarchy, 3));
        Assert.True(hierarchy.Edits.Delete(Row(hierarchy, 2)));
        Assert.Equal(0UL, hierarchy.SelectedId);
        Assert.Null(hierarchy.Edits.Renaming);

        hierarchy.Selected = Row(hierarchy, 1);
        Assert.True(hierarchy.Edits.Delete(Row(hierarchy, 5)));
        Assert.Equal(1UL, hierarchy.SelectedId);
        Assert.True(hierarchy.Edits.Delete());
        Assert.Equal(0UL, hierarchy.SelectedId);

        hierarchy.Selected = Row(hierarchy, 5);
        hierarchy.Search = "Grid";
        Assert.False(hierarchy.Edits.Delete(), "picked, and hidden by the search");

        Assert.Equal([2UL, 5UL, 1UL], changes.Cast<DeleteChange>().Select(change => change.Entity));
        Assert.Equal(3, changes.Cast<DeleteChange>().Select(change => change.Token).Distinct().Count());
    }

    /// <summary>
    /// Against a world: a delete takes the entity and everything under it out, the rows under its
    /// parent close up, and it is undone as "delete" and its name; the undo puts all of it back -
    /// named, where it was among its siblings, its values as they were, and under it what was -
    /// and picks it; the redo takes it again, and the undo after brings it back again.
    /// </summary>
    [Fact]
    public void ADeleteIsUndoneAsItWas()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        ulong parent = Spawned(world, "Parent");
        ulong first = Spawned(world, "First", parent);
        ulong second = Spawned(world, "Second", parent);
        ulong under = Spawned(world, "Under", first);
        world.WriteTransform(first, Transform.Identity with { TranslationX = 3f });
        Show(editor);

        Assert.True(editor.Hierarchy.Edits.Delete(Row(editor.Hierarchy, first)));
        Show(editor);

        Assert.False(Exists(world, first));
        Assert.False(Exists(world, under));
        Assert.Equal(0u, Row(editor.Hierarchy, second).Order);
        Assert.Equal("Undo delete First", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);

        ulong back = editor.Hierarchy.SelectedId;
        Assert.NotEqual(first, back);
        Assert.Equal("First", world.EntityName(back));
        Assert.Equal(parent, world.ParentOf(back));
        Assert.Equal((0u, 1u), (Row(editor.Hierarchy, back).Order, Row(editor.Hierarchy, second).Order));
        Assert.Equal(3f, world.ReadTransform(back)!.Value.TranslationX);
        EntityViewModel underBack = Assert.Single(editor.Hierarchy.Entities, row => row.Parent == back);
        Assert.Equal("Under", underBack.Label);

        editor.History.Redo.Execute();
        Show(editor);
        Assert.False(Exists(world, back));
        Assert.Equal(0UL, editor.Hierarchy.SelectedId);

        editor.History.Undo.Execute();
        Show(editor);
        ulong again = editor.Hierarchy.SelectedId;
        Assert.NotEqual(back, again);
        Assert.Equal(parent, world.ParentOf(again));
        Assert.Equal(0u, Row(editor.Hierarchy, again).Order);
    }

    /// <summary>
    /// What was done to a deleted entity, and to what was under it, before it went finds it when
    /// it is back: a rename of it undone, and a move of something under it undone.
    /// </summary>
    [Fact]
    public void WhatWasDoneBeforeADeleteFindsItBack()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        ulong lamp = Spawned(world, "Lamp");
        ulong shade = Spawned(world, "Shade");
        Show(editor);

        editor.Hierarchy.Selected = Row(editor.Hierarchy, lamp);
        Show(editor);
        editor.Inspector.EntityHeader.Name = "Lantern";
        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAt(Row(editor.Hierarchy, shade), Row(editor.Hierarchy, lamp), DropSide.Onto)!));
        Show(editor);

        Assert.True(editor.Hierarchy.Edits.Delete(Row(editor.Hierarchy, lamp)));
        Assert.False(Exists(world, shade), "under it, it went with it");

        editor.History.Undo.Execute();
        Show(editor);
        ulong lampBack = editor.Hierarchy.SelectedId;
        ulong shadeBack = Assert.Single(editor.Hierarchy.Entities, row => row.Parent == lampBack).Id;
        Assert.Equal(("Lantern", "Shade"), (world.EntityName(lampBack), world.EntityName(shadeBack)));

        editor.History.Undo.Execute();
        Assert.Null(world.ParentOf(shadeBack));

        editor.History.Undo.Execute();
        Assert.Equal("Lamp", world.EntityName(lampBack));

        editor.History.Redo.Execute();
        editor.History.Redo.Execute();
        Assert.Equal(("Lantern", lampBack), (world.EntityName(lampBack), world.ParentOf(shadeBack)));
    }

    /// <summary>
    /// A creation deleted and brought back, then undone, takes out what it is now; done again, it
    /// is another entity, which the delete done again takes out, and its undo brings back.
    /// </summary>
    [Fact]
    public void ACreationDeletedAndBroughtBackIsFoundAsItIsNow()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);

        editor.Hierarchy.Edits.Create(NewEntity.PointLight, null);
        ulong made = Shown(editor);
        editor.Hierarchy.Edits.EndRename(false);
        Assert.True(editor.Hierarchy.Edits.Delete(Row(editor.Hierarchy, made)));

        editor.History.Undo.Execute();
        ulong back = Shown(editor);
        Assert.NotEqual(made, back);

        editor.History.Undo.Execute();
        Assert.False(Exists(world, back), "the creation undone takes out what it is now");

        editor.History.Redo.Execute();
        ulong again = Shown(editor);
        Assert.True(Exists(world, again));

        editor.History.Redo.Execute();
        Assert.False(Exists(world, again), "the delete done again finds it");

        editor.History.Undo.Execute();
        ulong last = Shown(editor);
        Assert.Equal("Point Light", world.EntityName(last));
    }

    /// <summary>
    /// Renamed as what an undone delete brought back, and its creation undone and done again, what
    /// it is now is renamed: what it came back as is followed to what it was made again as.
    /// </summary>
    [Fact]
    public void WhatWasDoneToACreationBroughtBackFindsItMadeAgain()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);

        editor.Hierarchy.Edits.Create(NewEntity.PointLight, null);
        ulong made = Shown(editor);
        editor.Hierarchy.Edits.EndRename(false);
        editor.Hierarchy.Edits.Delete(Row(editor.Hierarchy, made));
        editor.History.Undo.Execute();
        ulong back = Shown(editor);

        editor.Hierarchy.Edits.BeginRename(Row(editor.Hierarchy, back));
        editor.Hierarchy.Edits.RenameText = "Lamp";
        editor.Hierarchy.Edits.EndRename(true);
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.False(Exists(world, back));

        editor.History.Redo.Execute();
        ulong again = Shown(editor);
        editor.History.Redo.Execute();
        Assert.Equal("Lamp", world.EntityName(again));
    }

    /// <summary>
    /// What is made from the hierarchy is named as it arrives, and Enter gives the name as one more
    /// change; made again by a redo, it is not.
    /// </summary>
    [Fact]
    public void ANewEntityIsNamedAsItArrives()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);

        editor.Hierarchy.Edits.Create(NewEntity.Empty, null);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
        ulong made = Shown(editor);

        Assert.Equal(made, editor.Hierarchy.Edits.Renaming?.Id);
        Assert.Equal("Entity", editor.Hierarchy.Edits.RenameText);
        editor.Hierarchy.Edits.RenameText = "Spawner";
        Assert.True(editor.Hierarchy.Edits.EndRename(true));
        Assert.Equal("Spawner", world.EntityName(made));
        Assert.Equal("Undo rename", editor.History.UndoName);

        editor.History.Undo.Execute();
        Assert.Equal("Entity", world.EntityName(made));
        editor.History.Undo.Execute();
        editor.History.Redo.Execute();
        Shown(editor);
        Assert.Null(editor.Hierarchy.Edits.Renaming);
    }

    /// <summary>What Stop brought back, as other entities, is what the history finds of them.</summary>
    [Fact]
    public void WhatStopBroughtBackIsFoundByTheHistory()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        ulong before = Spawned(world, "Crate");
        Show(editor);

        editor.Hierarchy.Edits.BeginRename(Row(editor.Hierarchy, before));
        editor.Hierarchy.Edits.RenameText = "Barrel";
        editor.Hierarchy.Edits.EndRename(true);

        ulong after = Spawned(world, "Barrel");
        editor.Respawned([(before, after)]);
        editor.History.Undo.Execute();

        Assert.Equal("Crate", world.EntityName(after));
    }

    /// <summary>
    /// A delete is forgotten when the game's scripts are built again with a component it kept
    /// moved, as a removal is - what the engine kept is of the component as it was - and kept
    /// otherwise.
    /// </summary>
    [Fact]
    public void ADeleteKeepingAComponentBuiltAgainIsForgotten()
    {
        var kept = new DeletedEntity();
        kept.Record(new Placement(0, 0), [Snapshots.Component(7), Snapshots.Component(9)]);
        var history = new History();
        history.Record(new DeleteChange(1, "Crate", 1, kept));

        Assert.Equal(0, history.Move([], [Snapshots.Component(8)]));
        Assert.Equal(1, history.Count);
        Assert.Equal(1, history.Move([], [Snapshots.Component(9)]));
        Assert.Equal(0, history.Count);
    }

    /// <summary>An editor on a world, making what it makes in a scene of that world.</summary>
    private static (EditorViewModel Editor, SceneId Scene) Editor(World world)
    {
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world))
        {
            Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0],
        };

        Show(editor);
        return (editor, scene);
    }

    private static void Show(EditorViewModel editor)
    {
        editor.Refresh();
        editor.Show();
    }

    /// <summary>What is picked once the capture after a change has shown.</summary>
    private static ulong Shown(EditorViewModel editor)
    {
        Show(editor);
        return editor.Hierarchy.SelectedId;
    }

    private static bool Exists(World world, ulong entity)
    {
        try
        {
            world.ComponentsOf(entity);
            return true;
        }
        catch (AbyssException gone) when (gone.Status == AbyssStatus.EntityNotFound)
        {
            return false;
        }
    }

    /// <summary>An entity with a transform and a name, last under <paramref name="parent"/>, or last at the top.</summary>
    private static ulong Spawned(World world, string name, ulong parent = 0)
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = Transform.Identity;
        ulong entity = batch.Entities[0];
        world.Apply(commands);

        world.SetEntityName(entity, name);
        if (parent != 0)
        {
            world.Place(entity, parent, 0, keepWorld: false);
        }

        return entity;
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
