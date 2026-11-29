using Abyss.Core;
using Abyss.Core.Scenes;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// A field naming an entity - an <see cref="EntityRef"/> - in the Inspector: a row that knows it,
/// set as one change; and what its button lists to pick, as the Hierarchy's tree has it.
/// </summary>
public sealed class EntitySlotTests
{
    private const ulong Entity = 1;

    /// <summary>A component holding a speed and an <see cref="EntityRef"/>, as the world describes it.</summary>
    private static ComponentSnapshot Follower(ulong target, bool hinted = true) =>
        Snapshots.Described(
            9,
            "Follower",
            16,
            Snapshots.Field("Speed", 0, 2),
            new FieldSnapshot("Target", 8, FieldKind.U64, [FieldValue.Whole(target)])) with
        {
            Hints = hinted ? [new FieldHint("Target") { Entity = true }] : [],
        };

    private static FieldViewModel Row(InspectorViewModel inspector, string row) =>
        inspector.Components.Single(each => each.Name == "Follower").Fields.Single(field => field.Name == row);

    /// <summary>
    /// A field naming an entity is a row that knows it, holding the entity; set, the number is written
    /// as one change; emptied, it names none; a row that is not one cannot be, nor can one the world
    /// says nothing of as an entity, which is its number.
    /// </summary>
    [Fact]
    public void AnEntityRowHoldsAnEntityAndIsSetAsOneChange()
    {
        var inspector = new InspectorViewModel();
        inspector.Apply(Snapshots.Of(1, [Snapshots.Entity(1), Snapshots.Entity(2), Snapshots.Entity(3)], selected: Entity, components: [Follower(2)]));
        List<Change> changes = Changes.All(inspector);

        FieldViewModel target = Row(inspector, "Target");
        Assert.True(target.NamesEntity);
        Assert.False(target.IsEntity);
        Assert.False(target.ReadOnly);
        Assert.Equal(2UL, target.Named);
        Assert.False(Row(inspector, "Speed").NamesEntity);
        Assert.Null(Row(inspector, "Speed").Named);
        Assert.False(Row(inspector, "Speed").Point(3));

        Assert.True(target.Point(3));
        FieldChange change = Assert.IsType<FieldChange>(Assert.Single(changes));
        Assert.Equal((FieldValue.Whole(3UL), 8), (change.After.Value, change.After.Offset));
        Assert.Equal(3UL, target.Named);

        Assert.True(target.Point(0));
        Assert.Equal(0UL, target.Named);

        var plain = new InspectorViewModel();
        plain.Apply(Snapshots.Of(1, [Snapshots.Entity(1)], selected: Entity, components: [Follower(2, hinted: false)]));
        Assert.False(Row(plain, "Target").NamesEntity);
        Assert.False(Row(plain, "Target").Point(3));
    }

    /// <summary>
    /// A delete undone puts the entity back as another, and what named it from outside what was
    /// deleted names it again: a follower's target.
    /// </summary>
    [Fact]
    public void AnEntityDeletedAndPutBackIsNamedAgain()
    {
        using World world = World.Create();
        ComponentType<Holder> holder = world.RegisterComponent<Holder>(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Target", 8, FieldKind.U64, 1)],
            [new FieldHint("Target") { Entity = true }]);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world)) { Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0] };
        ulong target = Spawned(world, "Target");
        ulong follower = Spawned(world, "Follower");
        world.AddComponent(follower, holder.Id);
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes[8..], target);
        world.WriteComponent(follower, holder.Id, 0, bytes);
        editor.Refresh();
        editor.Show();

        Assert.True(editor.Hierarchy.Edits.Delete(editor.Hierarchy.Entities.Single(row => row.Id == target)));
        editor.Refresh();
        editor.Show();
        editor.History.Undo.Execute();
        editor.Refresh();
        editor.Show();

        ulong back = editor.Hierarchy.SelectedId;
        Assert.NotEqual(target, back);
        world.ReadComponent(follower, holder.Id, bytes);
        Assert.Equal(back, BitConverter.ToUInt64(bytes[8..]));
    }

    /// <summary>
    /// The follower and its target deleted together and put back by one undo: the follower names the
    /// target as it is now, whichever of the two is above the other, and so comes back after it.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoEntitiesDeletedTogetherAndPutBackNameEachOther(bool followerAbove)
    {
        using World world = World.Create();
        ComponentType<Holder> holder = world.RegisterComponent<Holder>(
            [new ComponentFieldSpec("Speed", 0, FieldKind.F32, 1), new ComponentFieldSpec("Target", 8, FieldKind.U64, 1)],
            [new FieldHint("Target") { Entity = true }]);
        SceneId scene = world.CreateScene();
        var editor = new EditorViewModel(new Immediately(world)) { Maker = (into, document) => SceneFile.Apply(into, document, scene).Entities[0] };
        ulong above = Spawned(world, followerAbove ? "Follower" : "Target");
        ulong below = Spawned(world, followerAbove ? "Target" : "Follower");
        (ulong follower, ulong target) = followerAbove ? (above, below) : (below, above);
        world.AddComponent(follower, holder.Id);
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes[8..], target);
        world.WriteComponent(follower, holder.Id, 0, bytes);
        editor.Refresh();
        editor.Show();

        (ulong first, ulong second) = (above, below);
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == first));
        editor.Hierarchy.Click(editor.Hierarchy.Entities.Single(row => row.Id == second), toggle: true);
        Assert.True(editor.Hierarchy.Edits.Delete());
        editor.Refresh();
        editor.Show();
        editor.History.Undo.Execute();
        editor.Refresh();
        editor.Show();

        ulong followerBack = editor.Hierarchy.Entities.Single(row => row.Label == "Follower").Id;
        ulong targetBack = editor.Hierarchy.Entities.Single(row => row.Label == "Target").Id;
        Assert.NotEqual(target, targetBack);
        world.ReadComponent(followerBack, holder.Id, bytes);
        Assert.Equal(targetBack, BitConverter.ToUInt64(bytes[8..]));
    }

    /// <summary>An entity with a transform and a name, at the top.</summary>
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

    /// <summary>A component of a speed and an entity, as a game's would be laid out; written as bytes.</summary>
    private readonly record struct Holder(float Speed, ulong Target);

    private sealed class Immediately(World world) : IEngineGateway
    {
        public void Post(Action<World> work) => work(world);
    }

    /// <summary>
    /// What an entity slot lists is every entity as the tree has them, a child after its parent and
    /// one deeper, folded away or not, the engine's own left out; and each is called what its row is.
    /// </summary>
    [Fact]
    public void ASlotListsTheEntitiesAsTheTreeHasThem()
    {
        var hierarchy = new HierarchyViewModel();
        hierarchy.Apply(Snapshots.Of(
            1,
            [
                Snapshots.Named(1, "Car"),
                Snapshots.Child(2, 1, "Wheel"),
                Snapshots.Child(3, 2, "Light"),
                Snapshots.Named(4, "Tow"),
                Snapshots.Engine(5),
            ]));
        hierarchy.ExpandAll(false);

        Assert.Equal(
            [("Car", 0), ("Wheel", 1), ("Light", 2), ("Tow", 0)],
            hierarchy.Pickable().Select(each => (each.Row.Label, each.Depth)));
        Assert.Equal("Wheel", hierarchy.LabelOf(2));
    }
}
