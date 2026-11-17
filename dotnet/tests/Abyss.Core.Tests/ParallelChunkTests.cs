using System.Collections.Concurrent;
using System.Numerics;

namespace Abyss.Core.Tests;

/// <summary>
/// <see cref="SystemContext.ForEachChunkParallel"/>: a system's chunks run a slice at a time across
/// threads, every row once, and a slice refused whatever would be written from several threads.
/// </summary>
public sealed class ParallelChunkTests
{
    private const float Dt = 0.5f;

    /// <summary>
    /// Every row is in exactly one slice, a slice never crosses from one chunk into another, and a
    /// chunk is cut into slices of the size asked for, the last of each shorter: two tables of rows,
    /// neither a whole number of slices.
    /// </summary>
    [Fact]
    public void TheSlicesCoverEveryRowOnceAndStayInOneChunk()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(10_001, position, velocity);
        world.Spawn(2_500, position, velocity, health);

        var slices = new ConcurrentBag<(ulong First, int Count)>();
        var seen = new ConcurrentDictionary<ulong, int>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Slices", [position.Write()], context =>
            context.ForEachChunkParallel(
                (Chunk chunk, in SystemContext slice) =>
                {
                    ReadOnlySpan<ulong> entities = chunk.Entities;
                    slices.Add((entities[0], entities.Length));
                    foreach (ulong entity in entities)
                    {
                        seen.AddOrUpdate(entity, 1, (_, count) => count + 1);
                    }
                },
                minimumSlice: 1_000));

        schedule.Run(Dt);

        Assert.Equal(12_501, seen.Count);
        Assert.All(seen.Values, count => Assert.Equal(1, count));

        // At a thousand rows at least, 10,001 rows are eleven slices and 2,500 three — unless the
        // machine's cores ask for bigger ones, which the counts below allow for.
        int size = Math.Max(1_000, (12_501 + (Environment.ProcessorCount * 4) - 1) / (Environment.ProcessorCount * 4));
        int expected = ((10_001 + size - 1) / size) + ((2_500 + size - 1) / size);
        Assert.Equal(expected, slices.Count);
        Assert.All(slices, slice => Assert.InRange(slice.Count, 1, size));

        // The shorter slices are the chunks' last: one each.
        Assert.Equal(
            (10_001 % size == 0 ? 0 : 1) + (2_500 % size == 0 ? 0 : 1),
            slices.Count(slice => slice.Count < size));
    }

    /// <summary>
    /// A slice's entities and every one of its columns start at its first row, each column by its
    /// own element's size: a slice writes each entity's own number into a 12-byte and an 8-byte
    /// component, and every entity reads back its own.
    /// </summary>
    [Fact]
    public void ASlicesEntitiesAndColumnsStartAtItsFirstRow()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(5_000, position, health);

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Number", [position.Write(), health.Write()], static context =>
            context.ForEachChunkParallel(
                static (Chunk chunk, in SystemContext slice) =>
                {
                    ReadOnlySpan<ulong> entities = chunk.Entities;
                    Span<Position> positions = chunk.GetSpan<Position>(0);
                    Span<Health> healths = chunk.GetSpan<Health>(1);
                    Assert.Equal(entities.Length, positions.Length);
                    Assert.Equal(entities.Length, healths.Length);
                    for (int i = 0; i < entities.Length; i++)
                    {
                        positions[i].Z = (uint)entities[i];
                        healths[i].Max = (int)(uint)entities[i];
                    }
                },
                minimumSlice: 100));

        schedule.Run(Dt);

        using var query = world.CreateQuery(position.Read(), health.Read());
        using var chunks = query.Resolve();
        int checkedRows = 0;
        foreach (Chunk chunk in chunks)
        {
            ReadOnlySpan<ulong> entities = chunk.Entities;
            ReadOnlySpan<Position> positions = chunk.GetReadOnlySpan<Position>(0);
            ReadOnlySpan<Health> healths = chunk.GetReadOnlySpan<Health>(1);
            for (int i = 0; i < entities.Length; i++)
            {
                Assert.Equal((uint)entities[i], positions[i].Z);
                Assert.Equal((int)(uint)entities[i], healths[i].Max);
                checkedRows++;
            }
        }

        Assert.Equal(5_000, checkedRows);
    }

    /// <summary>
    /// What a slice is given to read: the delta time, the frame and a resource, as the system's
    /// own context has them, and the same result as the loop on one thread.
    /// </summary>
    [Fact]
    public void ASliceReadsTheFramesTimeAndAResource()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var pull = world.RegisterResource<Pull>();
        world.InsertResource(pull);
        world.ResourceValue(pull).Strength = 3f;
        world.Spawn(4_000, position, velocity);

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Fall", [position.Write()], default, [pull.Read()], static context =>
            context.ForEachChunkParallel(
                static (Chunk chunk, in SystemContext slice) =>
                {
                    float strength = slice.Resource<Pull>(0).Value.Strength;
                    foreach (ref Position place in chunk.GetSpan<Position>(0))
                    {
                        place.Y -= strength * slice.DeltaTime;
                        place.X = slice.Frame;
                    }
                },
                minimumSlice: 256));

        schedule.Run(Dt);
        schedule.Run(Dt);

        using var query = world.CreateQuery(position.Read());
        using var chunks = query.Resolve();
        foreach (Position place in chunks[0].GetReadOnlySpan<Position>(0))
        {
            Assert.Equal(-3f * Dt * 2, place.Y);
            Assert.Equal(1f, place.X);
        }
    }

    /// <summary>
    /// What changes the world, or is kept for the system as a whole, is refused a slice by its
    /// context: each would be written from several threads at once. The refusal fails the system
    /// as its own exception would, naming what was used.
    /// </summary>
    [Theory]
    [InlineData("Commands")]
    [InlineData("Gizmos")]
    [InlineData("Assets")]
    [InlineData("Scenes")]
    [InlineData("Services")]
    [InlineData("Localization")]
    [InlineData("Events")]
    [InlineData("ResourceMut")]
    [InlineData("ForEachChunkParallel")]
    [InlineData("ChunkCollection.Dispose")]
    public void ASlicesContextRefusesWhatChangesTheWorld(string member)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var pull = world.RegisterResource<Pull>();
        world.InsertResource(pull);
        world.Spawn(3_000, position);

        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Refused", [position.Write()], default, [pull.Read()], context =>
            context.ForEachChunkParallel(
                (Chunk chunk, in SystemContext slice) =>
                {
                    switch (member)
                    {
                        case "Commands": _ = slice.Commands; break;
                        case "Gizmos": _ = slice.Gizmos; break;
                        case "Assets": _ = slice.Assets; break;
                        case "Scenes": _ = slice.Scenes; break;
                        case "Services": _ = slice.Services; break;
                        case "Localization": _ = slice.Localization; break;
                        case "Events": _ = slice.Events<Position>(); break;
                        case "ResourceMut": slice.ResourceMut<Pull>(0).Value.Strength = 1f; break;
                        case "ChunkCollection.Dispose": slice.Chunks.Dispose(); break;
                        default: slice.ForEachChunkParallel(static (Chunk _, in SystemContext _) => { }); break;
                    }
                },
                minimumSlice: 500));

        schedule.Run(Dt);

        SystemFailure failure = Assert.Single(failures);
        var refused = Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Contains(member, refused.Message, StringComparison.Ordinal);
        Assert.Contains("several threads", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The same refused through what the body brought with it rather than its context: the world,
    /// the system's command buffer and its gizmos, taken before the call and used inside it.
    /// </summary>
    [Theory]
    [InlineData("world")]
    [InlineData("commands")]
    [InlineData("gizmos")]
    public void WhatTheBodyBroughtIsRefusedToo(string what)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(3_000, position);

        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add(
            "Brought",
            [position.Write()],
            context =>
            {
                CommandBuffer commands = context.Commands;
                Gizmos gizmos = context.Gizmos;
                context.ForEachChunkParallel(
                    (Chunk chunk, in SystemContext slice) =>
                    {
                        switch (what)
                        {
                            case "world":
                                world.Spawn(1, position);
                                break;
                            case "commands":
                                commands.Despawn(chunk.Entities[0]);
                                break;
                            default:
                                gizmos.Line(Vector3.Zero, Vector3.One, Vector4.One);
                                break;
                        }
                    },
                    minimumSlice: 500);
            },
            structural: StructuralAccess.Everything);

        schedule.Run(Dt);

        SystemFailure failure = Assert.Single(failures);
        var refused = Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Contains("several threads", refused.Message, StringComparison.Ordinal);
        Assert.Equal(3_000, world.EntityCount);
    }

    /// <summary>
    /// A system of a few rows runs as one slice, on the thread that asked, and keeps the same rules:
    /// a test with a few entities finds what a game with thousands would.
    /// </summary>
    [Fact]
    public void AFewRowsAreOneSliceWithTheSameRules()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(10, position);

        int slices = 0;
        int asking = 0;
        int ran = 0;
        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Few", [position.Write()], context =>
        {
            asking = Environment.CurrentManagedThreadId;
            context.ForEachChunkParallel((Chunk chunk, in SystemContext slice) =>
            {
                slices++;
                ran = Environment.CurrentManagedThreadId;
                _ = slice.Commands;
            });
        });

        schedule.Run(Dt);

        Assert.Equal(1, slices);
        Assert.Equal(asking, ran);
        Assert.IsType<InvalidOperationException>(Assert.Single(failures).Exception);
    }

    /// <summary>
    /// A slice that throws fails the system with its own exception — not one wrapped round it — and
    /// the thread that asked is left as it was: the world answers it again after the frame.
    /// </summary>
    [Fact]
    public void AThrowingSliceFailsTheSystemWithItsOwnException()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(8_000, position);

        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Throws", [position.Write()], static context =>
            context.ForEachChunkParallel(
                static (Chunk chunk, in SystemContext slice) => throw new ArithmeticException("a slice broke"),
                minimumSlice: 1_000));

        schedule.Run(Dt);

        SystemFailure failure = Assert.Single(failures);
        Assert.IsType<ArithmeticException>(failure.Exception);
        Assert.Equal("a slice broke", failure.Exception.Message);

        // Every slice ran on a thread marked for its while, and the mark went with it.
        world.Spawn(1, position);
        Assert.Equal(8_001, world.EntityCount);
    }

    /// <summary>
    /// Once a slice has thrown, the slices not yet begun are skipped: a body that throws on every
    /// slice runs on fewer slices than there are, at most about one a thread.
    /// </summary>
    [Fact]
    public void AThrowingSliceStopsTheSlicesNotYetBegun()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4_000, position);

        int ran = 0;
        int slices = 0;
        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Throws", [position.Write()], context =>
        {
            // As many slices as the run cuts: a few a core, of one row at least.
            int size = Math.Max(1, (4_000 + (Environment.ProcessorCount * 4) - 1) / (Environment.ProcessorCount * 4));
            slices = (4_000 + size - 1) / size;
            context.ForEachChunkParallel(
                (Chunk chunk, in SystemContext slice) =>
                {
                    Interlocked.Increment(ref ran);
                    throw new ArithmeticException("every slice breaks");
                },
                minimumSlice: 1);
        });

        schedule.Run(Dt);

        Assert.IsType<ArithmeticException>(Assert.Single(failures).Exception);
        Assert.InRange(ran, 1, slices - 1);
    }

    /// <summary>
    /// Two systems run in parallel, each cutting its chunks into slices at the same time: both
    /// finish, every row written once a frame, frame after frame.
    /// </summary>
    [Fact]
    public void TwoSystemsRunInParallelSliceAtOnce()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(6_000, position, velocity);

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Move", [position.Write()], static context =>
            context.ForEachChunkParallel(
                static (Chunk chunk, in SystemContext slice) =>
                {
                    foreach (ref Position place in chunk.GetSpan<Position>(0))
                    {
                        place.X += 1f;
                    }
                },
                minimumSlice: 500));
        schedule.Add("Speed", [velocity.Write()], static context =>
            context.ForEachChunkParallel(
                static (Chunk chunk, in SystemContext slice) =>
                {
                    foreach (ref Velocity speed in chunk.GetSpan<Velocity>(0))
                    {
                        speed.X += 2f;
                    }
                },
                minimumSlice: 500));

        for (int frame = 0; frame < 5; frame++)
        {
            schedule.RunParallel(Dt);
            world.Spawn(1, position);
        }

        using var query = world.CreateQuery([position.Read(), velocity.Read()]);
        using var chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            Assert.All(chunk.GetReadOnlySpan<Position>(0).ToArray(), place => Assert.Equal(5f, place.X));
            Assert.All(chunk.GetReadOnlySpan<Velocity>(1).ToArray(), speed => Assert.Equal(10f, speed.X));
        }

        Assert.Equal(6_005, world.EntityCount);
    }

    /// <summary>
    /// The slices are shared out: every slice waits until a second thread has taken one, which
    /// one thread running them all in turn never would.
    /// </summary>
    [Fact]
    public void TheSlicesRunOnMoreThanOneThread()
    {
        if (Environment.ProcessorCount < 2)
        {
            return;   // one core has nobody to share slices with
        }

        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4_000, position);

        var threads = new ConcurrentDictionary<int, bool>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("Shared", [position.Write()], context =>
            context.ForEachChunkParallel(
                (Chunk chunk, in SystemContext slice) =>
                {
                    threads.TryAdd(Environment.CurrentManagedThreadId, true);
                    SpinWait.SpinUntil(() => threads.Count >= 2, TimeSpan.FromSeconds(10));
                },
                minimumSlice: 1_000));

        schedule.Run(Dt);

        Assert.True(threads.Count >= 2, $"the slices ran on {threads.Count} thread(s)");
    }

    [Fact]
    public void ANullBodyIsRefused()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Nothing", [position.Write()], static context => context.ForEachChunkParallel(null!));

        schedule.Run(Dt);

        Assert.IsType<ArgumentNullException>(Assert.Single(failures).Exception);
    }

    [Fact]
    public void ASliceOfFewerThanOneRowIsRefused()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        var failures = new List<SystemFailure>();
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Zero", [position.Write()], static context =>
            context.ForEachChunkParallel(static (Chunk _, in SystemContext _) => { }, minimumSlice: 0));

        schedule.Run(Dt);

        Assert.IsType<ArgumentOutOfRangeException>(Assert.Single(failures).Exception);
    }

    /// <summary>A system with nothing matched runs no slice.</summary>
    [Fact]
    public void NoRowsAreNoSlices()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        int slices = 0;
        using var schedule = new Schedule(world);
        schedule.SystemFailed = failure => throw failure.Exception;
        schedule.Add("None", [position.Write()], context =>
            context.ForEachChunkParallel((Chunk _, in SystemContext _) => slices++));

        schedule.Run(Dt);

        Assert.Equal(0, slices);
    }

    private struct Pull
    {
        public float Strength;
    }
}
