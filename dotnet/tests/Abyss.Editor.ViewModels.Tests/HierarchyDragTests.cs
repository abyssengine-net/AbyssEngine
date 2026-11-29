using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Arranging the hierarchy by dragging a row: onto another row to put it under that one, and up or
/// down to put it in another place among its siblings.
/// </summary>
public sealed class HierarchyDragTests
{
    private static readonly string[] Instanced = ["PrefabInstance", "Transform"];

    /// <summary>What a prefab supplied inside an instance carries, as a load puts it on.</summary>
    private static readonly string[] Supplied = ["PrefabPart", "Transform"];

    /// <summary>
    /// Light, Camera and Grid with nothing above them, and under Grid three cubes, 4, 5 and 6; and
    /// an instance of a prefab, Lamp, with a shade under it.
    /// </summary>
    private static HierarchyViewModel Scene()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Light"),
            Snapshots.Named(2, "Camera"),
            Snapshots.Named(3, "Grid"),
            Snapshots.Child(4, 3, "Cube 4"),
            Snapshots.Child(5, 3, "Cube 5"),
            Snapshots.Child(6, 3, "Cube 6"),
            Snapshots.Carrying(7, "Lamp", Instanced),
            Snapshots.Carrying(8, "Shade", Supplied, 7),
        ]));
        return hierarchy;
    }

    private static EntityViewModel Row(HierarchyViewModel hierarchy, ulong id) =>
        hierarchy.Entities.Single(row => row.Id == id);

    /// <summary>
    /// Onto a row is its last child, a line in from it; above and below a row are beside it; and
    /// below one whose children are shown is its first child, where the line under it is drawn.
    /// </summary>
    [Fact]
    public void ARowGoesOntoAnotherOrBesideIt()
    {
        HierarchyViewModel hierarchy = Scene();
        EntityViewModel light = Row(hierarchy, 1);
        EntityViewModel grid = Row(hierarchy, 3);

        HierarchyDrop onto = hierarchy.Edits.DropAt(light, Row(hierarchy, 5), DropSide.Onto)!;
        Assert.Equal((new Placement(5, 0), 2, true), (onto.To, onto.Depth, onto.CanDrop));

        Assert.Equal(new Placement(3, 4), hierarchy.Edits.DropAt(Row(hierarchy, 6), Row(hierarchy, 4), DropSide.Above)!.To);
        Assert.Equal(new Placement(3, 6), hierarchy.Edits.DropAt(Row(hierarchy, 4), Row(hierarchy, 5), DropSide.Below)!.To);

        HierarchyDrop first = hierarchy.Edits.DropAt(light, grid, DropSide.Below)!;
        Assert.Equal((new Placement(3, 4), 1), (first.To, first.Depth));

        grid.IsExpanded = false;
        HierarchyDrop after = hierarchy.Edits.DropAt(light, grid, DropSide.Below)!;
        Assert.Equal((new Placement(0, 7), 0), (after.To, after.Depth));

        Assert.Equal(new Placement(3, 0), hierarchy.Edits.DropAt(Row(hierarchy, 7), grid, DropSide.Onto)!.To);
        Assert.Equal(new Placement(0, 0), hierarchy.Edits.DropAtEnd(light)!.To);
    }

    /// <summary>Letting go where the entity already is asks for nothing.</summary>
    [Fact]
    public void ADropWhereItAlreadyIsIsNone()
    {
        HierarchyViewModel hierarchy = Scene();

        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 4), Row(hierarchy, 5), DropSide.Above));
        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 5), Row(hierarchy, 4), DropSide.Below));
        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 6), Row(hierarchy, 3), DropSide.Onto));
        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 2), Row(hierarchy, 3), DropSide.Above));
        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 4), Row(hierarchy, 4), DropSide.Below));
        Assert.Null(hierarchy.Edits.DropAtEnd(Row(hierarchy, 7)));
    }

    /// <summary>
    /// Under itself or under what is under it, what a prefab supplied inside an instance, and
    /// anything while the list is searched, is refused, and says why; a drop that is refused asks
    /// for nothing. Into an instance is not, where what goes is the scene's addition to it, which
    /// moves out again as anything of the scene does; nor is an instance's own root.
    /// </summary>
    [Fact]
    public void WhatCannotGoIsRefusedAndSaysWhy()
    {
        HierarchyViewModel hierarchy = Scene();
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        HierarchyDrop under = hierarchy.Edits.DropAt(Row(hierarchy, 3), Row(hierarchy, 4), DropSide.Onto)!;
        Assert.Contains("under itself", under.Refused, StringComparison.Ordinal);
        Assert.Null(hierarchy.Edits.DropAt(Row(hierarchy, 3), Row(hierarchy, 3), DropSide.Onto));

        Assert.Contains("Lamp", hierarchy.Edits.WhyNotDragged(Row(hierarchy, 8)), StringComparison.Ordinal);
        Assert.Contains("Lamp", hierarchy.Edits.DropAt(Row(hierarchy, 8), Row(hierarchy, 1), DropSide.Above)!.Refused, StringComparison.Ordinal);
        Assert.Equal(new Placement(7, 0), hierarchy.Edits.DropAt(Row(hierarchy, 1), Row(hierarchy, 7), DropSide.Onto)!.To);
        Assert.Equal(new Placement(7, 8), hierarchy.Edits.DropAt(Row(hierarchy, 1), Row(hierarchy, 8), DropSide.Above)!.To);
        Assert.True(hierarchy.Edits.DropAt(Row(hierarchy, 7), Row(hierarchy, 1), DropSide.Above)!.CanDrop);

        Assert.False(hierarchy.Edits.Drop(under));
        Assert.Empty(changes);

        hierarchy.Apply(Snapshots.Of(2,
        [
            Snapshots.Carrying(7, "Lamp", Instanced),
            Snapshots.Carrying(8, "Shade", Supplied, 7),
            Snapshots.Child(1, 7, "Light"),
            Snapshots.Named(3, "Grid"),
            Snapshots.Child(4, 3, "Cube 4"),
        ]));
        Assert.Null(hierarchy.Edits.WhyNotDragged(Row(hierarchy, 1)));
        Assert.True(hierarchy.Edits.DropAt(Row(hierarchy, 1), Row(hierarchy, 7), DropSide.Above)!.CanDrop);

        hierarchy.Search = "Cube";
        Assert.Contains("search", hierarchy.Edits.WhyNotDragged(Row(hierarchy, 4)), StringComparison.Ordinal);

        hierarchy.Search = string.Empty;
        hierarchy.ShowEngineEntities = true;
        hierarchy.Apply(Snapshots.Of(2, [Snapshots.Engine(9), Snapshots.Named(1, "Light")]));
        Assert.Contains("engine", hierarchy.Edits.WhyNotDragged(Row(hierarchy, 9)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A drop is a move to post and remember, of the entity dragged to where the drop said; the row
    /// is picked, and the parent it went under opened so it is on screen.
    /// </summary>
    [Fact]
    public void ADropIsAMoveAndShowsWhereItWent()
    {
        HierarchyViewModel hierarchy = Scene();
        EntityViewModel grid = Row(hierarchy, 3);
        grid.IsExpanded = false;
        var changes = new List<Change>();
        hierarchy.Edits.Changed += changes.Add;

        Assert.True(hierarchy.Edits.Drop(hierarchy.Edits.DropAt(Row(hierarchy, 1), grid, DropSide.Onto)!));

        MoveChange moved = Assert.IsType<MoveChange>(Assert.Single(changes));
        Assert.Equal((1UL, new Placement(3, 0), false), (moved.Entity, moved.To, moved.From.Done));
        Assert.Equal(1UL, hierarchy.SelectedId);
        Assert.True(grid.IsExpanded);
    }

    /// <summary>
    /// Siblings are listed in the order the engine keeps them, the entities with no parent and a
    /// parent's children alike, and by index where there is none.
    /// </summary>
    [Fact]
    public void SiblingsAreListedInTheEnginesOrder()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(1,
        [
            Snapshots.Named(1, "Light") with { Order = 2 },
            Snapshots.Named(2, "Camera") with { Order = 0 },
            Snapshots.Named(3, "Grid") with { Order = 1 },
            Snapshots.Child(4, 3, "Cube 4") with { Order = 1 },
            Snapshots.Child(5, 3, "Cube 5") with { Order = 0 },
            Snapshots.Named(6, "New"),
        ]));

        Assert.Equal(["Camera", "Grid", "Cube 5", "Cube 4", "Light", "New"], hierarchy.Entities.Select(row => row.Label));
    }

    /// <summary>
    /// Against a world: a drop moves the entity where it said, keeping where it is in the world;
    /// one undo puts it back with the transform it had, and a redo where it went with the one it
    /// was given.
    /// </summary>
    [Fact]
    public void AMoveIsUndoneToExactlyWhereItWas()
    {
        using World world = World.Create();
        ulong parent = Spawned(world, 4, 2);
        ulong entity = Spawned(world, 10, 1);
        Transform started = world.ReadTransform(entity)!.Value;

        var editor = new EditorViewModel(new Immediately(world));
        editor.Refresh();
        editor.Show();

        EntityViewModel dragged = Row(editor.Hierarchy, entity);
        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAt(dragged, Row(editor.Hierarchy, parent), DropSide.Onto)!));

        Assert.Equal(parent, world.ParentOf(entity));
        Transform moved = world.ReadTransform(entity)!.Value;
        Assert.Equal((3f, 0.5f), (moved.TranslationX, moved.ScaleX));

        editor.History.Undo.Execute();
        Assert.Null(world.ParentOf(entity));
        Assert.Equal(started, world.ReadTransform(entity));

        editor.History.Redo.Execute();
        Assert.Equal(parent, world.ParentOf(entity));
        Assert.Equal(moved, world.ReadTransform(entity));
    }


    /// <summary>
    /// Against a world: the entities with no parent are listed in the order the engine keeps, which
    /// a move changes and the next capture shows.
    /// </summary>
    [Fact]
    public void TheHierarchyListsTheWorldsOrder()
    {
        using World world = World.Create();
        ulong[] made = [Spawned(world, 0, 1), Spawned(world, 0, 1), Spawned(world, 0, 1)];

        var editor = new EditorViewModel(new Immediately(world));
        editor.Refresh();
        editor.Show();
        Assert.Equal(made, Listed(editor, made));

        Assert.True(editor.Hierarchy.Edits.Drop(editor.Hierarchy.Edits.DropAt(Row(editor.Hierarchy, made[2]), Row(editor.Hierarchy, made[0]), DropSide.Above)!));
        editor.Refresh();
        editor.Show();

        Assert.Equal([made[2], made[0], made[1]], Listed(editor, made));
    }

    /// <summary>The ones of <paramref name="made"/> the hierarchy lists, in its order.</summary>
    private static ulong[] Listed(EditorViewModel editor, ulong[] made) =>
        [.. editor.Hierarchy.Entities.Select(row => row.Id).Where(made.Contains)];

    private static ulong Spawned(World world, float x, float scale)
    {
        Transform transform = Transform.Identity;
        transform.TranslationX = x;
        transform.ScaleX = transform.ScaleY = transform.ScaleZ = scale;

        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        batch.GetSpan<Transform>(0)[0] = transform;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    /// <summary>An engine thread that is this one: posted work runs at once, on the world given.</summary>
    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }
}
