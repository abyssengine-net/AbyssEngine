using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// What loading a game's rebuilt scripts does to the history: each entry about a component
/// registered again is moved onto it, and what cannot be is forgotten with everything further from
/// now than it.
/// </summary>
public sealed class HistoryMoveTests
{
    private const ulong Entity = 1;

    /// <summary>A number in the other component, which nothing is moving.</summary>
    private static readonly ComponentId Elsewhere = new(3);

    /// <summary>An edit is moved to where its field is now, and to the kind it is there.</summary>
    [Fact]
    public void AnEditIsMovedToWhereItsFieldIsNow()
    {
        using World world = World.Create();
        ComponentMove move = Move(world);
        var history = new History();
        history.Record(Edit(move.From, 0, 1, 2, "Bob.Height"));
        history.Record(Edit(move.From, 4, 3, 4, "Bob.Speed"));

        Assert.Equal(0, history.Move([move], []));

        List<Change> replayed = [];
        history.Replay += (change, _) => replayed.Add(change);
        history.Undo.Execute();
        history.Undo.Execute();

        FieldChange speed = Assert.IsType<FieldChange>(replayed[0]);
        Assert.Equal(new FieldEdit(Entity, move.To, 0, FieldKind.I32, 3), speed.Before);
        FieldChange height = Assert.IsType<FieldChange>(replayed[1]);
        Assert.Equal(new FieldEdit(Entity, move.To, 4, FieldKind.F32, 2), height.After);
    }

    /// <summary>
    /// An edit of a field that is gone cannot be undone, so it is forgotten with everything done
    /// before it, and what came after still steps back in order.
    /// </summary>
    [Fact]
    public void AnEditOfAFieldThatIsGoneIsForgottenWithWhatCameBefore()
    {
        using World world = World.Create();
        ComponentMove move = Move(world);
        var history = new History();
        history.Record(Edit(Elsewhere, 0, 0, 1, "first"));
        history.Record(Edit(move.From, 8, 0, 1, "Bob.Phase"));
        history.Record(Edit(move.From, 0, 0, 1, "Bob.Height"));
        history.Record(Edit(Elsewhere, 0, 1, 2, "last"));

        Assert.Equal(2, history.Move([move], []));

        Assert.Equal(2, history.Count);
        Assert.Equal("Undo last", history.UndoName);
        history.Undo.Execute();
        Assert.Equal("Undo Bob.Height", history.UndoName);
    }

    /// <summary>What can be redone is moved too, and forgotten the same way, further ahead of now.</summary>
    [Fact]
    public void WhatCanBeRedoneIsMovedAndForgottenTheSameWay()
    {
        using World world = World.Create();
        ComponentMove move = Move(world);
        var history = new History();
        history.Record(Edit(move.From, 0, 0, 1, "Bob.Height"));
        history.Record(new RemoveComponentChange(Entity, [move.From], [], "Bob", 1));
        history.Undo.Execute();
        history.Undo.Execute();

        // Redone next is the edit, and after it the removal, whose kept value is of the old Bob.
        Assert.Equal(1, history.Move([move], []));

        Assert.True(history.CanRedo);
        Assert.Equal("Redo Bob.Height", history.RedoName);
        history.Redo.Execute();
        Assert.False(history.CanRedo);
    }

    /// <summary>An add is moved to the component as it is now, and one of a component that is gone is forgotten.</summary>
    [Fact]
    public void AnAddIsMovedToTheComponentAsItIsNow()
    {
        using World world = World.Create();
        ComponentMove move = Move(world);
        var brought = new AddedComponents();
        brought.Record([Elsewhere.Value], [move.From]);

        var history = new History();
        history.Record(new AddComponentChange(Entity, "Bob", brought));
        Assert.Equal(0, history.Move([move], []));

        List<Change> replayed = [];
        history.Replay += (change, _) => replayed.Add(change);
        history.Undo.Execute();

        AddComponentChange add = Assert.IsType<AddComponentChange>(Assert.Single(replayed));
        Assert.Equal([move.To], add.Brought.Ids);
        Assert.True(add.Brought.HadBefore(Elsewhere));

        history.Redo.Execute();
        Assert.Equal(1, history.Move([], [move.To]));
        Assert.False(history.CanUndo);
    }

    /// <summary>
    /// An add of a component renamed is done again by the name it has now, since the name it had
    /// finds nothing once no code declares it.
    /// </summary>
    [Fact]
    public void AnAddOfAComponentRenamedIsDoneAgainByItsNewName()
    {
        using World world = World.Create();
        ComponentId bob = world.RegisterComponent<Before>(
            [new("Height", 0, FieldKind.F32, 1), new("Speed", 4, FieldKind.F32, 1), new("Phase", 8, FieldKind.F32, 1)],
            "Bob").Id;
        ComponentId bobbing = world.RegisterComponent<Before>(
            [new("Height", 0, FieldKind.F32, 1), new("Speed", 4, FieldKind.F32, 1), new("Phase", 8, FieldKind.F32, 1)],
            "Bobbing").Id;
        ComponentMove move = world.MoveComponent(bob, bobbing);

        var brought = new AddedComponents();
        brought.Record([], [bob]);
        var history = new History();
        history.Record(new AddComponentChange(Entity, "Bob", brought));
        history.Record(new AddComponentChange(Entity, "Transform", new AddedComponents()));

        Assert.Equal(0, history.Move([move], []));
        Assert.Equal("Undo add Transform", history.UndoName);

        List<Change> replayed = [];
        history.Replay += (change, _) => replayed.Add(change);
        history.Undo.Execute();
        Assert.Equal("Undo add Bobbing", history.UndoName);
        history.Undo.Execute();

        AddComponentChange add = Assert.IsType<AddComponentChange>(replayed[1]);
        Assert.Equal(("Bobbing", bobbing), (add.Component, Assert.Single(add.Brought.Ids)));
        Assert.Equal("Transform", Assert.IsType<AddComponentChange>(replayed[0]).Component);
    }

    /// <summary>
    /// A component edited in the Scene view is kept whole, bytes of a layout a rebuilt component may
    /// not have, so an edit of one registered again is forgotten with what came before; one of a
    /// component nothing moved is kept as it was.
    /// </summary>
    [Fact]
    public void AnEditInTheSceneOfAComponentRegisteredAgainIsForgotten()
    {
        using World world = World.Create();
        ComponentMove move = Move(world);
        var history = new History();
        history.Record(new SceneEditChange(Entity, Elsewhere, [1], [2], "edit Fence"));
        history.Record(new SceneEditChange(Entity, move.From, [1], [2], "edit Bob"));
        history.Record(Edit(Elsewhere, 0, 1, 2, "last"));

        Assert.Equal(2, history.Move([move], []));
        Assert.Equal(1, history.Count);

        var kept = new History();
        var fence = new SceneEditChange(Entity, Elsewhere, [1], [2], "edit Fence");
        kept.Record(fence);
        Assert.Equal(0, kept.Move([move], []));
        List<Change> replayed = [];
        kept.Replay += (change, _) => replayed.Add(change);
        kept.Undo.Execute();
        Assert.Same(fence, Assert.Single(replayed));
    }

    /// <summary>
    /// An edit of a list's item is moved to the same field of the same item, past the first too,
    /// and an edit of its count to the list it is now.
    /// </summary>
    [Fact]
    public void AnEditOfAListIsMovedItemByItem()
    {
        using World world = World.Create();
        ComponentId before = world.RegisterList<Before>(
            [new("Height", 0, FieldKind.F32, 1), new("Speed", 4, FieldKind.F32, 1), new("Phase", 8, FieldKind.F32, 1)], [], "Bobs", default).Id;
        ComponentId after = world.RegisterList<After>(
            [new("Speed", 0, FieldKind.I32, 1), new("Height", 4, FieldKind.F32, 1), new("Bobs", 8, FieldKind.U64, 1)], [], "Bobs", default).Id;
        ComponentMove move = world.MoveComponent(before, after);

        const int Count = ComponentSnapshot.ListCountOffset;
        var history = new History();
        history.Record(new FieldChange(new FieldEdit(Entity, before, Count, FieldKind.I32, 2), new FieldEdit(Entity, before, Count, FieldKind.I32, 3), "Items.Count"));
        history.Record(Edit(before, 2 * Marshal.SizeOf<Before>(), 1, 2, "Items[2].Height"));

        Assert.Equal(0, history.Move([move], []));

        List<Change> replayed = [];
        history.Replay += (change, _) => replayed.Add(change);
        history.Undo.Execute();
        history.Undo.Execute();

        FieldChange height = Assert.IsType<FieldChange>(replayed[0]);
        Assert.Equal(new FieldEdit(Entity, after, (2 * Marshal.SizeOf<After>()) + 4, FieldKind.F32, 1), height.Before);
        FieldChange count = Assert.IsType<FieldChange>(replayed[1]);
        Assert.Equal(new FieldEdit(Entity, after, Count, FieldKind.I32, 2), count.Before);
    }

    private static FieldChange Edit(ComponentId component, int offset, double before, double after, string name) =>
        new(new FieldEdit(Entity, component, offset, FieldKind.F32, before), new FieldEdit(Entity, component, offset, FieldKind.F32, after), name);

    /// <summary>
    /// <c>Bob</c> registered twice, as a game's rebuilt scripts would: the height from the first
    /// field to the second, the speed from the second to the first as a whole number, and the phase
    /// gone.
    /// </summary>
    private static ComponentMove Move(World world)
    {
        ComponentId before = world.RegisterComponent<Before>(
            [new("Height", 0, FieldKind.F32, 1), new("Speed", 4, FieldKind.F32, 1), new("Phase", 8, FieldKind.F32, 1)],
            "Bob").Id;
        ComponentId after = world.RegisterComponent<After>(
            [new("Speed", 0, FieldKind.I32, 1), new("Height", 4, FieldKind.F32, 1), new("Bobs", 8, FieldKind.U64, 1)],
            "Bob").Id;

        return world.MoveComponent(before, after);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Before
    {
        public float Height;
        public float Speed;
        public float Phase;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct After
    {
        public int Speed;
        public float Height;
        public ulong Bobs;
    }
}
