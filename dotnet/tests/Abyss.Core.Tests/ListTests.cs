using System.Numerics;
using System.Runtime.CompilerServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>One point a test path goes through, and how long it waits there: a list's item.</summary>
[AbyssList]
public partial struct TestWaypoint
{
    /// <summary>Where.</summary>
    public Vector3 Position;

    /// <summary>How long it waits there.</summary>
    public float Wait = 0.5f;
}

/// <summary>Something a test path is followed by: a plain component beside a list.</summary>
[AbyssComponent]
public partial struct TestWalker
{
    /// <summary>How far along it is.</summary>
    public int At;
}

/// <summary>
/// A list component declared from C#: registered by its generator as a list, never plain data;
/// each entity's reached through a view to read and write in place, which grows and goes stale; in
/// systems, each row's or a chunk's, on several threads too; given by commands; and kept whole by
/// a snapshot, a duplicate and a component taken off.
/// </summary>
public sealed partial class ListTests
{
    private static (World World, ListType<TestWaypoint> Path, ulong Entity) Pathed()
    {
        World world = World.Create();
        ListType<TestWaypoint> path = TestWaypoint.Register(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong entity = commands.Spawn(world.CreateArchetype(path.Id), 1).Entities[0];
        world.Apply(commands);
        return (world, path, entity);
    }

    private static TestWaypoint Point(float x, float wait = 0.5f) => new() { Position = new Vector3(x, 0f, 0f), Wait = wait };

    private static float[] Xs(World world, ulong entity) => [.. world.ListOf<TestWaypoint>(entity).ToArray().Select(point => point.Position.X)];

    /// <summary>
    /// Registered by its generator, a list is found by its name, can be added and is a list, never
    /// plain data; its item's fields and start are what the struct says; and it is no component
    /// to reach as one.
    /// </summary>
    [Fact]
    public void AListIsRegisteredAsAListOfItsItem()
    {
        (World world, ListType<TestWaypoint> path, _) = Pathed();
        using (world)
        {
            Assert.Equal(path.Id, world.ComponentByName("TestWaypoint"));
            Assert.Equal(path.Id, world.List<TestWaypoint>().Id);
            ComponentTraits traits = world.TraitsOf(path.Id);
            Assert.True(traits.HasFlag(ComponentTraits.List) && traits.HasFlag(ComponentTraits.CanBeAdded));
            Assert.False(traits.HasFlag(ComponentTraits.PlainData));
            Assert.True(world.IsList(path.Id));
            Assert.Null(world.LayoutOf(path.Id));

            ListLayout item = world.ListLayoutOf(path.Id)!;
            Assert.Equal((Unsafe.SizeOf<TestWaypoint>(), 4), (item.ItemSize, item.ItemAlign));
            Assert.Equal(["Position.X", "Position.Y", "Position.Z", "Wait"], item.Fields.Select(field => field.Name));
            Assert.Null(world.ListLayoutOf(TestWalker.Register(world).Id));

            Assert.Throws<InvalidOperationException>(() => world.Component<TestWaypoint>());
        }
    }

    /// <summary>
    /// Each entity's list starts empty, and is added to, put into, taken out of, written in place,
    /// walked, cleared and grown past the room it had, keeping what it holds; and a new item the
    /// engine makes, sizing it up from none, starts as the struct's initializers say.
    /// </summary>
    [Fact]
    public void AListIsAddedToTakenFromAndWrittenInPlace()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            DynamicList<TestWaypoint> list = world.ListOf<TestWaypoint>(entity);
            Assert.Equal((0, 0), (list.Count, list.Capacity));

            list.Add(Point(1f));
            list.Add(Point(3f));
            list.Insert(1, Point(2f));
            list.AddRange([Point(4f), Point(5f), Point(6f)]);
            Assert.True(list.Capacity >= 6);
            Assert.Equal([1f, 2f, 3f, 4f, 5f, 6f], Xs(world, entity));

            list.RemoveAt(0);
            list.RemoveAtSwapBack(0);
            Assert.Equal([6f, 3f, 4f, 5f], Xs(world, entity));

            list[1].Wait = 9f;
            foreach (ref TestWaypoint point in list)
            {
                point.Position.Y = 1f;
            }

            Assert.Equal(9f, world.ListOf<TestWaypoint>(entity)[1].Wait);
            Assert.All(world.ListOf<TestWaypoint>(entity).ToArray(), point => Assert.Equal(1f, point.Position.Y));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.ListOf<TestWaypoint>(entity)[4]);

            for (int i = 0; i < 1000; i++)
            {
                list.Add(Point(i));
            }

            Assert.Equal(1004, list.Count);
            Assert.Equal([6f, 3f, 4f, 5f, 0f], Xs(world, entity)[..5]);
            Assert.Equal(999f, list[1003].Position.X);

            list.Clear();
            Assert.Equal(0, world.ListCount(entity, path.Id));
            world.ResizeList(entity, path.Id, 2);
            Assert.All(world.ListOf<TestWaypoint>(entity).ToArray(), point => Assert.Equal(0.5f, point.Wait));
        }
    }

    /// <summary>A view used after a structural change throws, rather than reading memory the change moved.</summary>
    [Fact]
    public void AListReachedBeforeAStructuralChangeIsStaleAfterIt()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            DynamicList<TestWaypoint> list = world.ListOf<TestWaypoint>(entity);
            list.Add(Point(1f));

            world.AddComponent(entity, TestWalker.Register(world).Id);

            string? said = null;
            try
            {
                _ = list.Count;
            }
            catch (InvalidOperationException stale)
            {
                said = stale.Message;
            }

            Assert.Contains("structural change", said, StringComparison.Ordinal);
            Assert.Equal([1f], Xs(world, entity));
            _ = path;
        }
    }

    /// <summary>
    /// The raw calls the editor and scenes use: an entity's items read, written at an offset, set
    /// whole and sized, and a write past them refused.
    /// </summary>
    [Fact]
    public void AListsItemsAreReadWrittenAndSetAsBytes()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            world.SetList(entity, path, [Point(1f), Point(2f)]);
            byte[] items = world.ReadList(entity, path.Id);
            Assert.Equal(2 * Unsafe.SizeOf<TestWaypoint>(), items.Length);

            int wait = world.ListLayoutOf(path.Id)!.Fields.Single(field => field.Name == "Wait").Offset;
            world.WriteList(entity, path.Id, Unsafe.SizeOf<TestWaypoint>() + wait, BitConverter.GetBytes(7f));
            Assert.Equal(7f, world.ListOf<TestWaypoint>(entity)[1].Wait);
            Assert.Throws<AbyssException>(() => world.WriteList(entity, path.Id, 2 * Unsafe.SizeOf<TestWaypoint>(), BitConverter.GetBytes(7f)));

            world.SetList(entity, path.Id, items);
            Assert.Equal(0.5f, world.ListOf<TestWaypoint>(entity)[1].Wait);
            Assert.Throws<AbyssException>(() => world.WriteComponent(entity, path.Id, 0, new byte[4]));
        }
    }

    /// <summary>
    /// A command buffer's spawn gives each entity an empty list of its own, which a set fills; its
    /// add leaves a list an entity holds as it is; and a list is no column to read as a span.
    /// </summary>
    [Fact]
    public void CommandsSpawnAnEmptyListAndSetIt()
    {
        (World world, ListType<TestWaypoint> path, ulong first) = Pathed();
        using (world)
        {
            ComponentType<TestWalker> walker = TestWalker.Register(world);
            world.ListOf<TestWaypoint>(first).Add(Point(1f));

            CommandBuffer commands = world.CreateCommandBuffer();
            SpawnBatch spawned = commands.Spawn(world.CreateArchetype(path.Id, walker.Id), 3);
            ulong[] made = spawned.Entities.ToArray();
            commands.SetList(made[1], path, [Point(5f), Point(6f)]);
            commands.AddComponents(world.CreateArchetype(path.Id), [first]);
            world.Apply(commands);

            Assert.Empty(Xs(world, made[0]));
            Assert.Equal([5f, 6f], Xs(world, made[1]));
            Assert.Equal([1f], Xs(world, first));

            Assert.True(Refused(world, path.Write(), chunk => _ = chunk.GetReadOnlySpan<NativeListHeader>(0).Length), "a list is no span, though a header's size");
            Assert.True(Refused(world, walker.Write(), chunk => _ = chunk.GetLists<TestWaypoint>(0).Length), "a component is no list");
        }
    }

    /// <summary>
    /// A snapshot puts each list back as it was, one of an entity that went too; a duplicate's
    /// list is a copy of its own; and a list taken off comes back holding what it held.
    /// </summary>
    [Fact]
    public void AListIsKeptWholeByASnapshotADuplicateAndATake()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            world.SetList(entity, path, [Point(1f), Point(2f)]);

            using (WorldSnapshot snapshot = world.Snapshot())
            {
                Assert.Empty(snapshot.Unkept);
                world.ListOf<TestWaypoint>(entity).Add(Point(3f));
                Assert.NotNull(snapshot.Changed());
                snapshot.Restore();
                Assert.Equal([1f, 2f], Xs(world, entity));
            }

            world.KeepEntities(entity, 5);
            ulong copy = world.PutBackEntities(5)[0].Is;
            world.ListOf<TestWaypoint>(copy)[0].Position.X = 9f;
            Assert.Equal([9f, 2f], Xs(world, copy));
            Assert.Equal([1f, 2f], Xs(world, entity));

            Assert.Equal(1, world.TakeComponents(entity, [path.Id], 6));
            Assert.Throws<AbyssException>(() => world.ListCount(entity, path.Id));
            Assert.Equal(1, world.PutBackComponents(entity, 6));
            Assert.Equal([1f, 2f], Xs(world, entity));
        }
    }

    /// <summary>A list's item as its code is built again: a field taken out, one added that starts at 7.</summary>
    private struct RebuiltWaypoint
    {
        public int Label;
        public float Wait;
    }

    /// <summary>
    /// Built again, a list's items are carried onto the new list item by item, by their fields'
    /// names, what it no longer has said, and what it adds as a new item starts it; the name finds
    /// the new list.
    /// </summary>
    [Fact]
    public void AListMovesOntoTheOneBuiltAgain()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            world.SetList(entity, path, [Point(1f, wait: 2f), Point(3f, wait: 4f)]);
            ListType<RebuiltWaypoint> again = world.RegisterList<RebuiltWaypoint>(
                [new("Label", 0, FieldKind.I32, 1), new("Wait", 4, FieldKind.F32, 1)],
                [],
                "TestWaypoint",
                new RebuiltWaypoint { Label = 7, Wait = 0f });

            ComponentMove move = world.MoveComponent(path.Id, again.Id);

            Assert.Equal(1, move.Entities);
            Assert.Equal(["Position.X", "Position.Y", "Position.Z"], move.Dropped);
            Assert.Equal(again.Id, world.ComponentByName("TestWaypoint"));
            Assert.Equal([(7, 2f), (7, 4f)], world.ListOf<RebuiltWaypoint>(entity).ToArray().Select(item => (item.Label, item.Wait)));
        }
    }

    /// <summary>
    /// Built again with an item's field renamed, the name it had finds it, as a scene's does: its
    /// values are carried onto it rather than dropped.
    /// </summary>
    [Fact]
    public void AListBuiltAgainFindsAnItemsFieldByTheNameItHad()
    {
        (World world, ListType<TestWaypoint> path, ulong entity) = Pathed();
        using (world)
        {
            world.SetList(entity, path, [Point(1f, wait: 2f), Point(3f, wait: 4f)]);
            ListType<RebuiltWaypoint> again = world.RegisterList<RebuiltWaypoint>(
                [new("Label", 0, FieldKind.I32, 1), new("Pause", 4, FieldKind.F32, 1)],
                [new FieldHint("Pause") { FormerNames = ["Wait"] }],
                "TestWaypoint",
                new RebuiltWaypoint { Label = 7, Wait = 0f });

            ComponentMove move = world.MoveComponent(path.Id, again.Id);

            Assert.Equal([("Wait", "Pause")], move.Renamed);
            Assert.Equal([2f, 4f], world.ListOf<RebuiltWaypoint>(entity).ToArray().Select(item => item.Wait));
        }
    }

    /// <summary>Whether reaching a query's first chunk as <paramref name="reach"/> does is refused.</summary>
    private static bool Refused(World world, QueryTerm term, ChunkAction reach)
    {
        using Query query = world.CreateQuery(term);
        using ChunkCollection chunks = query.Resolve();
        try
        {
            reach(chunks[0]);
            return false;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    private delegate void ChunkAction(Chunk chunk);

    // -----------------------------------------------------------------------------------------
    // Systems with lists.
    // -----------------------------------------------------------------------------------------

    /// <summary>Each row's list, and its walker beside it: steps along the path, and adds a point.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Walk(ref TestWalker walker, DynamicList<TestWaypoint> path)
    {
        walker.At = path.Count;
        path.Add(Point(path.Count));
    }

    /// <summary>The same, a chunk's lists at a time.</summary>
    [AbyssSystem]
    private static void WalkChunked(Span<TestWalker> walkers, ListColumn<TestWaypoint> paths)
    {
        for (int row = 0; row < walkers.Length; row++)
        {
            DynamicList<TestWaypoint> path = paths[row];
            walkers[row].At = path.Count;
            path.Add(Point(path.Count));
        }
    }

    /// <summary>Each row's list read, its total wait counted.</summary>
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Count(ref TestWalker walker, ReadOnlyDynamicList<TestWaypoint> path)
    {
        float waited = 0f;
        foreach (TestWaypoint point in path)
        {
            waited += point.Wait;
        }

        walker.At = (int)waited;
    }

    /// <summary><see cref="Walk"/> on several threads, each growing its own rows' lists.</summary>
    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WalkParallel(ref TestWalker walker, DynamicList<TestWaypoint> path)
    {
        walker.At = path.Count;
        for (int i = 0; i < 20; i++)
        {
            path.Add(Point(path.Count, wait: 1f));
        }
    }

    private static (World World, ListType<TestWaypoint> Path, ComponentType<TestWalker> Walker, ulong[] Entities) Walkers(int count)
    {
        World world = World.Create();
        ListType<TestWaypoint> path = TestWaypoint.Register(world);
        ComponentType<TestWalker> walker = TestWalker.Register(world);
        CommandBuffer commands = world.CreateCommandBuffer();
        ulong[] entities = commands.Spawn(world.CreateArchetype(path.Id, walker.Id), count).Entities.ToArray();
        world.Apply(commands);
        return (world, path, walker, entities);
    }

    /// <summary>
    /// A system given each row's list, or a chunk's, writes and grows them; one given them to read
    /// reads them; and declared with them, its access is what its parameters say.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASystemIsGivenEachRowsList(bool chunked)
    {
        (World world, ListType<TestWaypoint> path, ComponentType<TestWalker> walker, ulong[] entities) = Walkers(3);
        using (world)
        using (var schedule = new Schedule(world))
        {
            if (chunked)
            {
                AddWalkChunked(schedule, walker, path);
            }
            else
            {
                AddWalk(schedule, walker, path);
            }

            schedule.Run(0.1f);
            schedule.Run(0.1f);
            schedule.Run(0.1f);

            Assert.All(entities, entity => Assert.Equal([0f, 1f, 2f], Xs(world, entity)));
        }

        (World reading, ListType<TestWaypoint> read, ComponentType<TestWalker> counted, ulong[] counting) = Walkers(1);
        using (reading)
        using (var schedule = new Schedule(reading))
        {
            reading.SetList(counting[0], read, [Point(0f, wait: 2f), Point(1f, wait: 3f)]);
            AddCount(schedule, counted, read);
            schedule.Run(0.1f);

            using Query query = reading.CreateQuery(counted.Read());
            using ChunkCollection chunks = query.Resolve();
            Assert.Equal(5, chunks[0].GetReadOnlySpan<TestWalker>(0)[0].At);
        }
    }

    /// <summary>On several threads, every row's list grows by what it was given, and none is another's.</summary>
    [Fact]
    public void AParallelSystemGrowsItsOwnRowsLists()
    {
        (World world, _, ComponentType<TestWalker> walker, ulong[] entities) = Walkers(5_000);
        using (world)
        using (var schedule = new Schedule(world))
        {
            AddWalkParallel(schedule, walker, world.List<TestWaypoint>());
            schedule.Run(0.1f);
            schedule.Run(0.1f);

            float[] expected = [.. Enumerable.Range(0, 40).Select(i => (float)i)];
            Assert.All(entities, entity => Assert.Equal(expected, Xs(world, entity)));
        }
    }
}
