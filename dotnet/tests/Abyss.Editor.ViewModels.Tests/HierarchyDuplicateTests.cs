using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;
using Abyss.Native;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Duplicating in the hierarchy: Ctrl+D, or Duplicate on a row's menu, makes a copy of an entity
/// and everything under it beside it, named with the next number after the original's name, and
/// picks it; one Ctrl+Z takes the copy out.
/// </summary>
public sealed class HierarchyDuplicateTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>What a prefab supplied inside an instance carries, as a load puts it on.</summary>
    private static readonly string[] Supplied = ["PrefabPart", "Transform"];

    /// <summary>
    /// Point Light, Grid, an instance of a prefab and Cube with nothing above them; under Grid,
    /// Cube, Cube (1) and one nothing named; under the instance, Shade.
    /// </summary>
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
            Snapshots.Child(7, 2, "Cube (1)"),
            Snapshots.Named(8, "Cube"),
        ]));
        return hierarchy;
    }

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    /// <summary>
    /// A copy is called what it copies with the first number in brackets after it that nothing
    /// beside it - under the same parent - is called, counting on from the number the name ends
    /// with; a name that does not end with one in brackets is taken whole.
    /// </summary>
    [Fact]
    public void ACopyIsNumberedAfterItsOriginal()
    {
        HierarchyViewModel hierarchy = Scene();

        Assert.Equal("Cube (2)", hierarchy.Edits.CopyName("Cube", 2));
        Assert.Equal("Cube (1)", hierarchy.Edits.CopyName("Cube", 0));
        Assert.Equal("Cube (2)", hierarchy.Edits.CopyName("Cube (1)", 2));
        Assert.Equal("Cube (4)", hierarchy.Edits.CopyName("Cube (3)", 2));
        Assert.Equal("Grid (1)", hierarchy.Edits.CopyName("Grid", 0));
        Assert.Equal("Wheel (x) (1)", hierarchy.Edits.CopyName("Wheel (x)", 0));
        Assert.Equal("Wheel(2) (1)", hierarchy.Edits.CopyName("Wheel(2)", 0));
        Assert.Equal("(2) (1)", hierarchy.Edits.CopyName("(2)", 0));
        Assert.Equal("Cube (-2) (1)", hierarchy.Edits.CopyName("Cube (-2)", 0));
        Assert.Equal("Cube (2147483647) (1)", hierarchy.Edits.CopyName("Cube (2147483647)", 0));

        DuplicateChange? copied = null;
        hierarchy.Edits.Changed += change => copied = change as DuplicateChange;
        hierarchy.Edits.Duplicate(Row(hierarchy, 3));
        Assert.Equal("Cube (2)", copied?.Called);
    }

    /// <summary>
    /// Nothing of the engine's own is duplicated, nor what a prefab put in an instance, and each
    /// says why; the instance itself is, as one change named for its row, its copy numbered; one
    /// nothing named has a copy with no name; each is kept under a number of its own, a delete's
    /// included.
    /// </summary>
    [Fact]
    public void WhatCannotBeDuplicatedSaysWhy()
    {
        HierarchyViewModel hierarchy = Scene();
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2,
        [
            Snapshots.Engine(9),
            Snapshots.Named(2, "Grid"),
            Snapshots.Child(4, 2),
            Snapshots.Carrying(5, "Lamp", Instanced),
            Snapshots.Carrying(6, "Shade", Supplied, 5),
        ]));
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.Contains("engine", hierarchy.Edits.WhyNotDuplicated(Row(hierarchy, 9)), StringComparison.Ordinal);
        Assert.Contains("instance of a prefab, Lamp", hierarchy.Edits.WhyNotDuplicated(Row(hierarchy, 6)), StringComparison.Ordinal);
        Assert.False(hierarchy.Edits.Duplicate(Row(hierarchy, 9)));
        Assert.False(hierarchy.Edits.Duplicate(Row(hierarchy, 6)));
        Assert.Empty(changes);

        Assert.Null(hierarchy.Edits.WhyNotDuplicated(Row(hierarchy, 5)));
        Assert.True(hierarchy.Edits.Duplicate(Row(hierarchy, 5)));
        Assert.True(hierarchy.Edits.Duplicate(Row(hierarchy, 4)));
        Assert.True(hierarchy.Edits.Delete(Row(hierarchy, 2)));
        hierarchy.Selected = Row(hierarchy, 9);
        Assert.False(hierarchy.Edits.Duplicate());

        DuplicateChange lamp = Assert.IsType<DuplicateChange>(changes[0]);
        Assert.Equal((5UL, "Lamp", "Lamp (1)", "duplicate Lamp"), (lamp.Entity, lamp.Title, lamp.Called, lamp.Name));
        DuplicateChange unnamed = Assert.IsType<DuplicateChange>(changes[1]);
        Assert.Equal((4UL, "#4", (string?)null), (unnamed.Entity, unnamed.Title, unnamed.Called));
        Assert.Equal(3, new[] { lamp.Token, unnamed.Token, Assert.IsType<DeleteChange>(changes[2]).Token }.Distinct().Count());
        Assert.Equal(3, changes.Count);
    }

    /// <summary>
    /// Duplicate copies the picked row on screen - not one a search hides - and gives a name being
    /// typed first, which the copy of that row is numbered from.
    /// </summary>
    [Fact]
    public void ADuplicateGivesANameBeingTypedFirst()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.False(hierarchy.Edits.Duplicate(), "nothing picked");

        hierarchy.Edits.BeginRename(Row(hierarchy, 3));
        hierarchy.Edits.RenameText = " Rock ";
        Assert.True(hierarchy.Edits.Duplicate());
        Assert.Null(hierarchy.Edits.Renaming);
        Assert.Equal(new NameChange(3, "Cube", "Rock"), changes[0]);
        Assert.Equal((3UL, "Rock (1)"), (Assert.IsType<DuplicateChange>(changes[1]).Entity, ((DuplicateChange)changes[1]).Called));

        hierarchy.Edits.BeginRename(Row(hierarchy, 1));
        hierarchy.Edits.RenameText = "Sun";
        Assert.True(hierarchy.Edits.Duplicate(Row(hierarchy, 8)));
        Assert.Equal(new NameChange(1, "Point Light", "Sun"), changes[2]);
        Assert.Equal("Cube (1)", Assert.IsType<DuplicateChange>(changes[3]).Called);

        hierarchy.Selected = Row(hierarchy, 5);
        hierarchy.Search = "Grid";
        Assert.False(hierarchy.Edits.Duplicate(), "picked, and hidden by the search");
        Assert.Equal(4, changes.Count);
    }

    /// <summary>
    /// Against a world: a duplicate copies the entity and everything under it, right after it among
    /// its siblings, numbered, its values as they are, and picks the copy, not named as it arrives;
    /// the original is as it was. Undone as "duplicate" and its name, the copy goes; done again, it
    /// is back where it was, another entity, and picked; undone again, it goes again.
    /// </summary>
    [Fact]
    public void ACopyIsMadeBesideItAndUndoneAndDoneAgain()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong parent = Spawned(world, "Parent");
        ulong first = Spawned(world, "First", parent);
        ulong second = Spawned(world, "Second", parent);
        ulong under = Spawned(world, "Under", first);
        world.WriteTransform(first, Transform.Identity with { TranslationX = 3f });
        Show(editor);
        DuplicateChange? made = null;
        tree.Edits.Changed += change => made = change as DuplicateChange;

        Assert.True(tree.Edits.Duplicate(Row(tree, first)));
        ulong copy = Shown(editor);

        Assert.NotEqual(first, copy);
        Assert.Equal(copy, made?.Copy.Entity);
        Assert.Empty(world.ReportTaken(made!.Token).Components);
        Assert.Null(tree.Edits.Renaming);
        Assert.Equal(("First (1)", parent), (world.EntityName(copy), world.ParentOf(copy)));
        Assert.Equal((0u, 1u, 2u), (Row(tree, first).Order, Row(tree, copy).Order, Row(tree, second).Order));
        Assert.Equal(3f, world.ReadTransform(copy)!.Value.TranslationX);
        ulong underCopy = Assert.Single(tree.Entities, row => row.Parent == copy).Id;
        Assert.Equal("Under", world.EntityName(underCopy));
        Assert.Equal((first, "First"), (world.ParentOf(under), world.EntityName(first)));
        Assert.Equal("Undo duplicate First", editor.History.UndoName);

        editor.History.Undo.Execute();
        Show(editor);
        Assert.False(Exists(world, copy));
        Assert.False(Exists(world, underCopy));
        Assert.Equal(1u, Row(tree, second).Order);
        Assert.Equal(0UL, made.Copy.Entity);

        editor.History.Redo.Execute();
        ulong again = Shown(editor);
        Assert.NotEqual(copy, again);
        Assert.Equal(("First (1)", parent), (world.EntityName(again), world.ParentOf(again)));
        Assert.Equal((1u, 2u), (Row(tree, again).Order, Row(tree, second).Order));
        Assert.Single(tree.Entities, row => row.Parent == again);

        editor.History.Undo.Execute();
        Assert.False(Exists(world, again));
    }

    /// <summary>
    /// What was done to a copy, and to what is under it, finds them when an undo has taken the copy
    /// out and a redo has put it back, as other entities.
    /// </summary>
    [Fact]
    public void WhatWasDoneToACopyFindsItBack()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;
        ulong lamp = Spawned(world, "Lamp");
        ulong bulb = Spawned(world, "Bulb", lamp);
        Show(editor);

        tree.Edits.Duplicate(Row(tree, lamp));
        ulong copy = Shown(editor);
        ulong bulbCopy = Assert.Single(tree.Entities, row => row.Parent == copy).Id;

        Renamed(tree, copy, "Lantern");
        Renamed(tree, bulbCopy, "Flame");
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        editor.History.Undo.Execute();
        Assert.False(Exists(world, copy));

        editor.History.Redo.Execute();
        ulong again = Shown(editor);
        editor.History.Redo.Execute();
        editor.History.Redo.Execute();
        Show(editor);

        Assert.Equal("Lantern", world.EntityName(again));
        Assert.Equal("Flame", world.EntityName(Assert.Single(tree.Entities, row => row.Parent == again).Id));
        Assert.Equal(("Lamp", "Bulb"), (world.EntityName(lamp), world.EntityName(bulb)));
    }

    /// <summary>What Stop brought back of a copy, as another entity, is what the duplicate's undo takes out.</summary>
    [Fact]
    public void WhatStopBroughtBackOfACopyIsWhatItsUndoTakesOut()
    {
        using World world = World.Create();
        (EditorViewModel editor, _) = Editor(world);
        ulong crate = Spawned(world, "Crate");
        Show(editor);

        editor.Hierarchy.Edits.Duplicate(Row(editor.Hierarchy, crate));
        ulong copy = Shown(editor);

        ulong back = Spawned(world, "Crate (1)");
        editor.Respawned([(copy, back)]);
        editor.History.Undo.Execute();

        Assert.False(Exists(world, back));
        Assert.True(Exists(world, copy), "what Stop took the place of is not the copy any more");
    }

    /// <summary>
    /// A copy of a scene's entity is saved as another entity, under a name of its own, where the
    /// original keeps the one its save gave it.
    /// </summary>
    [Fact]
    public void ACopyIsSavedAsAnotherEntity()
    {
        using World world = World.Create();
        (EditorViewModel editor, SceneId scene) = Editor(world);
        HierarchyViewModel tree = editor.Hierarchy;

        tree.Edits.Create(NewEntity.Empty, null);
        ulong made = Shown(editor);
        tree.Edits.EndRename(false);
        SceneEntity saved = Assert.Single(SceneFile.Capture(world, scene).Document.Entities);

        tree.Edits.Duplicate(Row(tree, made));
        Shown(editor);
        SceneEntity[] both = [.. SceneFile.Capture(world, scene).Document.Entities];

        Assert.Equal(2, both.Length);
        Assert.Equal(saved.Id, both.Single(entity => entity.Name == "Entity").Id);
        Assert.NotEqual(saved.Id, both.Single(entity => entity.Name == "Entity (1)").Id);
    }

    /// <summary>
    /// A duplicate whose copy an undo took out is forgotten when the game's scripts are built again
    /// with a component the copy carried moved, as a delete is, and kept otherwise.
    /// </summary>
    [Fact]
    public void ACopyTakenOutKeepingAComponentBuiltAgainIsForgotten()
    {
        var copied = new CopiedEntity();
        copied.Taken.Record(new Placement(0, 0), [Snapshots.Component(7)]);
        var history = new History();
        history.Record(new DuplicateChange(1, "Crate", "Crate (1)", 1, copied));

        Assert.Equal(0, history.Move([], [Snapshots.Component(8)]));
        Assert.Equal(1, history.Count);
        Assert.Equal(1, history.Move([], [Snapshots.Component(7)]));
        Assert.Equal(0, history.Count);
    }

    private static void Renamed(HierarchyViewModel tree, ulong entity, string name)
    {
        tree.Edits.BeginRename(Row(tree, entity));
        tree.Edits.RenameText = name;
        tree.Edits.EndRename(true);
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
