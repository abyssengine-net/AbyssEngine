namespace Abyss.Core.Tests;

/// <summary>
/// One entity's component, read and written by its type, as a system reaches another entity: a
/// component declared from C# whole, the engine's transform field by field, and an entity that is
/// gone, carries none, or is none at all answered with <c>false</c> rather than an exception.
/// </summary>
public sealed class EntityComponentsTests
{
    private static ulong[] Entities(World world, QueryTerm term)
    {
        using Query query = world.CreateQuery(term);
        var found = new List<ulong>();
        using ChunkCollection chunks = query.Resolve();
        foreach (Chunk chunk in chunks)
        {
            found.AddRange(chunk.Entities.ToArray());
        }

        return [.. found];
    }

    [Fact]
    public void AnotherEntitysComponentIsReadAndWrittenByItsType()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(2, position);
        world.Spawn(1, velocity);
        ulong[] placed = Entities(world, position.Read());
        ulong moving = Entities(world, velocity.Read())[0];

        Assert.True(world.Write(placed[1], new Position { X = 1f, Y = 2f, Z = 3f }));
        Assert.True(world.TryRead(placed[1], out Position read));
        Assert.Equal((1f, 2f, 3f), (read.X, read.Y, read.Z));
        Assert.True(world.TryRead(placed[0], out read));
        Assert.Equal(0f, read.X);

        // Carrying none, none at all, and gone: false, and the default.
        Assert.False(world.TryRead(moving, out read));
        Assert.Equal(default, read);
        Assert.False(world.Write(moving, new Position { X = 9f }));
        Assert.False(world.TryRead(EntityRef.None.Entity, out read));
        Assert.False(world.Write(EntityRef.None.Entity, new Position()));

        Assert.Throws<InvalidOperationException>(() => world.TryRead(placed[0], out Health _));
    }

    [Fact]
    public void ATransformIsWrittenFieldByFieldAndItsGlobalIsRead()
    {
        using var world = World.Create();
        var commands = world.CreateCommandBuffer();
        commands.Spawn(world.CreateArchetype(world.Transform().Id), 1);
        world.Apply(commands);
        ulong entity = Entities(world, world.Transform().Read())[0];

        var moved = new Transform { TranslationX = 4f, TranslationY = 5f, RotationW = 1f, ScaleX = 1f, ScaleY = 2f, ScaleZ = 1f };
        Assert.True(world.Write(entity, moved));
        Assert.True(world.TryRead(entity, out Transform read));
        Assert.Equal(moved, read);
        Assert.Equal(moved, world.ReadTransform(entity));
        Assert.True(world.TryRead(entity, out GlobalTransform _), "Bevy gives every transform its world one");
    }

    [Fact]
    public void ASystemReadsAndWritesAnotherEntityAndNotInsideParallelSlices()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(1, position);
        world.Spawn(3, velocity);
        ulong target = Entities(world, position.Read())[0];
        world.Write(target, new Position { X = 10f });

        float seen = 0f;
        Exception? refused = null;
        using var schedule = new Schedule(world);
        schedule.Add("Chase", [velocity.Write()], context =>
        {
            if (context.TryRead(target, out Position at))
            {
                seen = at.X;
                context.Write(target, new Position { X = at.X + 1f });
            }

            try
            {
                context.ForEachChunkParallel(static (Chunk _, in SystemContext slice) => slice.TryRead(0UL, out Position _));
            }
            catch (InvalidOperationException error)
            {
                refused = error;
            }
        });
        schedule.Run(1f / 60f);

        Assert.Equal(10f, seen);
        Assert.True(world.TryRead(target, out Position after));
        Assert.Equal(11f, after.X);
        Assert.NotNull(refused);
    }
}
