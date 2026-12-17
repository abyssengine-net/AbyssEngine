using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary><c>Bob</c> as a game first declared it: a height, a speed and a phase.</summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobBefore
{
    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How fast.</summary>
    public float Speed;

    /// <summary>Where it is.</summary>
    public float Phase;
}

/// <summary>
/// And as it declares it after an edit: the speed moved first and made a whole number, the phase
/// gone, a count new, and the height where it was.
/// </summary>
[AbyssComponent(Name = "Bob")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BobAfter
{
    /// <summary>How fast, in whole numbers now.</summary>
    public int Speed;

    /// <summary>How high.</summary>
    public float Height;

    /// <summary>How many times it has gone up and down.</summary>
    public ulong Bobs;
}

/// <summary>What a game's plugin keeps as a resource: how many turns it has taken.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TurnsTaken
{
    /// <summary>How many.</summary>
    public int Count;
}

/// <summary>
/// What loading a game's rebuilt scripts needs of the engine: a component registered again, every
/// value moved onto it by field name, one no longer declared taken off, and the old build's types
/// let go of.
/// </summary>
public sealed class ReloadTests
{
    /// <summary>A value follows its field's name, converted where its kind changed.</summary>
    [Fact]
    public void AValueFollowsItsFieldsName()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ulong entity = Spawn(world, before, new BobBefore { Height = 0.25f, Speed = 2.75f, Phase = 1.5f });
        ComponentType<BobAfter> after = BobAfter.Register(world);
        Assert.NotEqual(before.Id, after.Id);

        ComponentMove move = world.MoveComponent(before.Id, after.Id);

        Assert.Equal(1, move.Entities);
        Assert.Equal(["Phase"], move.Dropped);
        Assert.Equal(["Speed"], move.Converted);
        Assert.Equal(new BobAfter { Speed = 2, Height = 0.25f, Bobs = 0 }, Read(world, after, entity));
        Assert.DoesNotContain(before.Id, world.ComponentsOf(entity));
    }

    /// <summary>
    /// A component loaded again is listed where the one it replaced was, not after everything
    /// registered since: what keeps a game's component in its place in the inspector across a
    /// rebuild.
    /// </summary>
    [Fact]
    public void AComponentLoadedAgainIsListedWhereTheOneItReplacedWas()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ComponentType<Pace> pace = Pace.Register(world);

        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(before.Id, pace.Id), 1).Entities[0];
        world.Apply(commands);
        Assert.Equal([before.Id, pace.Id], world.ComponentsOf(entity));

        ComponentType<BobAfter> after = BobAfter.Register(world);
        world.MoveComponent(before.Id, after.Id);

        Assert.True(after.Id.Value > pace.Id.Value, "registered after it");
        Assert.Equal([after.Id, pace.Id], world.ComponentsOf(entity));
    }

    /// <summary>Where each value went is there to be asked, and a dropped one went nowhere.</summary>
    [Fact]
    public void WhereEachValueWentIsThereToBeAsked()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ComponentType<BobAfter> after = BobAfter.Register(world);

        ComponentMove move = world.MoveComponent(before.Id, after.Id);

        Assert.Equal(0, move.Entities);
        Assert.False(move.Lists);
        Assert.Equal((4, FieldKind.F32), move.Find(0));
        Assert.Equal((0, FieldKind.I32), move.Find(4));
        Assert.Null(move.Find(8));
    }

    /// <summary>
    /// Between two lists an offset into the items finds the same field of the same item, past the
    /// first too, where the move put its value.
    /// </summary>
    [Fact]
    public void BetweenTwoListsEachValueIsFoundInItsItem()
    {
        using World world = World.Create();
        ListType<BobBefore> before = world.RegisterList<BobBefore>(
            [new("Height", 0, FieldKind.F32, 1), new("Speed", 4, FieldKind.F32, 1), new("Phase", 8, FieldKind.F32, 1)], [], "Bobs", default);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(before.Id), 1).Entities[0];
        world.Apply(commands);
        world.SetList(entity, before, [new BobBefore { Height = 1f }, new BobBefore { Height = 2f }, new BobBefore { Height = 3f, Speed = 4.5f }]);
        ListType<BobAfter> after = world.RegisterList<BobAfter>(
            [new("Speed", 0, FieldKind.I32, 1), new("Height", 4, FieldKind.F32, 1), new("Bobs", 8, FieldKind.U64, 1)], [], "Bobs", default);

        ComponentMove move = world.MoveComponent(before.Id, after.Id);

        Assert.True(move.Lists);
        int was = Marshal.SizeOf<BobBefore>();
        int now = Marshal.SizeOf<BobAfter>();
        Assert.Equal(((2 * now) + 4, FieldKind.F32), move.Find(2 * was));
        Assert.Equal(((2 * now) + 0, FieldKind.I32), move.Find((2 * was) + 4));
        Assert.Null(move.Find((2 * was) + 8));
        Assert.Null(move.Find(-1));

        byte[] items = world.ReadList(entity, after.Id);
        Assert.Equal(3f, BitConverter.ToSingle(items, (2 * now) + 4));
        Assert.Equal(4, BitConverter.ToInt32(items, 2 * now));
    }

    /// <summary>An entity switched off moves too, which a query would have passed over.</summary>
    [Fact]
    public void AnEntitySwitchedOffMovesToo()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ulong entity = Spawn(world, before, new BobBefore { Height = 3f });
        Assert.True(world.SetActive(entity, false));
        ComponentType<BobAfter> after = BobAfter.Register(world);

        Assert.Equal(1, world.MoveComponent(before.Id, after.Id).Entities);
        Assert.Equal(3f, Read(world, after, entity).Height);
    }

    /// <summary>A component no longer declared is taken off everything that carries it.</summary>
    [Fact]
    public void AComponentNoLongerDeclaredIsTakenOff()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);
        ulong one = Spawn(world, before, default);
        ulong two = Spawn(world, before, default);

        Assert.Equal(2, world.StripComponent(before.Id));
        Assert.DoesNotContain(before.Id, world.ComponentsOf(one));
        Assert.DoesNotContain(before.Id, world.ComponentsOf(two));
    }

    /// <summary>Only what C# declared moves: a component with a Rust type is not bytes to copy.</summary>
    [Fact]
    public void OnlyWhatCSharpDeclaredMoves()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);

        AbyssException refused = Assert.Throws<AbyssException>(() => world.MoveComponent(before.Id, world.Transform().Id));
        Assert.Equal(AbyssStatus.ComponentNotPlainData, refused.Status);
        Assert.Throws<AbyssException>(() => world.StripComponent(world.Transform().Id));
    }

    /// <summary>An assembly's types are let go of, and the components they registered stay.</summary>
    [Fact]
    public void AnAssemblysTypesAreLetGoOf()
    {
        using World world = World.Create();
        ComponentType<BobBefore> before = BobBefore.Register(world);

        Assert.Equal(1, world.ForgetTypesFrom(typeof(BobBefore).Assembly));
        Assert.Throws<InvalidOperationException>(() => world.Component<BobBefore>());
        Assert.Equal("Bob", world.NameOf(before.Id));
    }

    /// <summary>
    /// The resources its plugins registered go from the world with its types, and so do the entities
    /// Bevy held them on: every build of a game's scripts let go of left one behind for each.
    /// </summary>
    [Fact]
    public void AnAssemblysResourcesGoWithTheEntitiesTheyWereHeldOn()
    {
        using World world = World.Create();
        int empty = EntitiesIn(world);

        world.InsertResource(world.RegisterResource<TurnsTaken>());
        world.RegisterResource<TurnsTaken>("Unheld");
        Assert.Equal(empty + 1, EntitiesIn(world));

        world.ForgetTypesFrom(typeof(TurnsTaken).Assembly);
        Assert.Equal(empty, EntitiesIn(world));
        Assert.Throws<InvalidOperationException>(() => world.Resource<TurnsTaken>());

        // Registered again, as the code built again registers it, it is held as any resource is.
        ResourceType<TurnsTaken> again = world.RegisterResource<TurnsTaken>();
        world.InsertResource(again);
        Assert.True(world.HasResource(again));
        Assert.Equal(empty + 1, EntitiesIn(world));
    }

    private static int EntitiesIn(World world)
    {
        world.Entities(0, [], out int total);
        return total;
    }

    private static ulong Spawn<T>(World world, ComponentType<T> component, T value)
        where T : unmanaged
    {
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch batch = commands.Spawn(world.CreateArchetype(component.Id), 1);
        batch.GetSpan<T>(0)[0] = value;
        ulong entity = batch.Entities[0];
        world.Apply(commands);
        return entity;
    }

    private static T Read<T>(World world, ComponentType<T> component, ulong entity)
        where T : unmanaged
    {
        var bytes = new byte[Marshal.SizeOf<T>()];
        world.ReadComponent(entity, component.Id, bytes);
        return MemoryMarshal.Read<T>(bytes);
    }
}
