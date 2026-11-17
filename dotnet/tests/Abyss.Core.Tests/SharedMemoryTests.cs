using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

[StructLayout(LayoutKind.Sequential)]
public struct Position
{
    public float X;
    public float Y;
    public float Z;
}

[StructLayout(LayoutKind.Sequential)]
public struct Velocity
{
    public float X;
    public float Y;
    public float Z;
}

[StructLayout(LayoutKind.Sequential)]
public struct Health
{
    public int Current;
    public int Max;
}

/// <summary>
/// Verifies the claim Phase 1 exists to establish: that C# writes land in Bevy's own storage, and
/// that the ways this architecture can go wrong are caught rather than silently tolerated.
/// </summary>
/// <remarks>
/// Several tests use explicit try/catch instead of <c>Assert.Throws</c>. That is not a style
/// choice: <see cref="Chunk"/> is a <c>ref struct</c> and cannot be captured by a lambda, which
/// is the same restriction that stops production code from letting chunk pointers outlive the
/// resolve that produced them.
/// </remarks>
public sealed class SharedMemoryTests
{
    [Fact]
    public void NativeLibraryMatchesTheExpectedAbi()
    {
        Assert.Equal(AbyssFfi.ExpectedAbiVersion, AbyssFfi.abyss_abi_version());
    }

    [Fact]
    public void RegistersComponentsAndSpawnsEntities()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        Assert.NotEqual(position.Id, velocity.Id);
        Assert.Equal(0, world.EntityCount);

        world.Spawn(1000, position, velocity);

        Assert.Equal(1000, world.EntityCount);
    }

    [Fact]
    public void ResolvesOneChunkPerArchetype()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        world.Spawn(500, position, velocity);

        using var query = world.CreateQuery(position.Write(), velocity.Read());
        var chunks = query.Resolve();

        Assert.Equal(1, chunks.Length);
        Assert.Equal(500, chunks[0].Count);
        Assert.Equal(500, chunks.EntityCount);
    }

    [Fact]
    public void WritesThroughSpansReachNativeStorage()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        world.Spawn(256, position, velocity);

        using var query = world.CreateQuery(position.Write(), velocity.Read());

        // Components spawn zeroed, so anything non-zero read back later must be what was written.
        foreach (var chunk in query.Resolve())
        {
            Span<Position> positions = chunk.GetSpan<Position>(0);
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i].X = i;
                positions[i].Y = i * 2;
            }
        }

        // A second, independent query proves the values live in the world rather than in some
        // buffer the first query happened to keep alive.
        using var verification = world.CreateQuery(position.Read());
        int seen = 0;
        foreach (var chunk in verification.Resolve())
        {
            ReadOnlySpan<Position> positions = chunk.GetReadOnlySpan<Position>(0);
            for (int i = 0; i < positions.Length; i++)
            {
                Assert.Equal((float)i, positions[i].X);
                Assert.Equal((float)(i * 2), positions[i].Y);
                Assert.Equal(0f, positions[i].Z);
                seen++;
            }
        }

        Assert.Equal(256, seen);
    }

    [Fact]
    public void EntityIdsAreDistinctAndMatchTheColumnLength()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(64, position);

        using var query = world.CreateQuery(position.Write());
        var chunk = query.Resolve()[0];

        ReadOnlySpan<ulong> entities = chunk.Entities;
        Assert.Equal(chunk.Count, entities.Length);
        Assert.Equal(chunk.GetSpan<Position>(0).Length, entities.Length);

        var distinct = new HashSet<ulong>();
        foreach (ulong entity in entities)
        {
            Assert.True(distinct.Add(entity), "entity ids within a chunk must be distinct");
        }
    }

    [Fact]
    public void QueryMatchesOnlyEntitiesWithEveryComponent()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        world.Spawn(10, position, velocity);
        world.Spawn(7, position);

        using var moving = world.CreateQuery(position.Read(), velocity.Read());
        Assert.Equal(10, moving.Resolve().EntityCount);

        using var anyPosition = world.CreateQuery(position.Read());
        var chunks = anyPosition.Resolve();
        Assert.Equal(2, chunks.Length);
        Assert.Equal(17, chunks.EntityCount);
    }

    [Fact]
    public void StaleChunksAreRejectedRatherThanDereferenced()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(8, position);

        using var query = world.CreateQuery(position.Write());
        var chunk = query.Resolve()[0];

        // Fine before the structural change.
        Assert.Equal(8, chunk.GetSpan<Position>(0).Length);

        // Spawning may move entities between tables and reallocate columns, so `chunk` now holds
        // pointers that must not be dereferenced.
        world.Spawn(1, position);

        InvalidOperationException? caught = null;
        try
        {
            _ = chunk.GetSpan<Position>(0);
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("Resolve", caught.Message, StringComparison.Ordinal);

        // Re-resolving makes it usable again, and picks up the new entity.
        Assert.Equal(9, query.Resolve().EntityCount);
    }

    [Fact]
    public void StaleChunksAlsoRejectEntityAccess()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        using var query = world.CreateQuery(position.Read());
        var chunk = query.Resolve()[0];
        world.Spawn(1, position);

        bool threw = false;
        try
        {
            _ = chunk.Entities;
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Assert.True(threw, "the entity span must be guarded by the same version stamp as columns");
    }

    [Fact]
    public void ReadOnlyColumnsRefuseWritableSpans()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(4, position, velocity);

        using var query = world.CreateQuery(position.Write(), velocity.Read());
        var chunk = query.Resolve()[0];

        bool threw = false;
        try
        {
            _ = chunk.GetSpan<Velocity>(1);
        }
        catch (InvalidOperationException)
        {
            threw = true;
        }

        Assert.True(threw, "a Read term must not yield a writable span");

        // The same column is fine to read.
        Assert.Equal(4, chunk.GetReadOnlySpan<Velocity>(1).Length);
    }

    [Fact]
    public void ColumnsRefuseBeingReadAsAMismatchedType()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        using var query = world.CreateQuery(position.Write());
        var chunk = query.Resolve()[0];

        // Health is 8 bytes, Position is 12. Reinterpreting one as the other would walk off the
        // end of the column, so it must be refused rather than reinterpreted.
        InvalidOperationException? caught = null;
        try
        {
            _ = chunk.GetSpan<Health>(0);
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("12-byte", caught.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void OutOfRangeColumnsAreRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(1, position);

        using var query = world.CreateQuery(position.Write());
        var chunk = query.Resolve()[0];

        int rejected = 0;
        foreach (int column in (int[])[1, -1, 99])
        {
            try
            {
                _ = chunk.GetSpan<Position>(column);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected++;
            }
        }

        Assert.Equal(3, rejected);
    }

    [Fact]
    public void EmptyWorldResolvesToNoChunks()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        using var query = world.CreateQuery(position.Read());
        var chunks = query.Resolve();

        Assert.Equal(0, chunks.Length);
        Assert.Equal(0, chunks.EntityCount);
    }

    [Fact]
    public void DuplicateQueryTermsAreRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        var error = Assert.Throws<AbyssException>(
            () => world.CreateQuery(position.Read(), position.Write()));
        Assert.Equal(AbyssStatus.DuplicateQueryTerm, error.Status);
    }

    [Fact]
    public void InvalidComponentLayoutsAreReportedNotPanicked()
    {
        using var world = World.Create();

        // A 12-byte component claiming 8-byte alignment is a layout Bevy asserts on. The
        // boundary has to turn that into an error rather than let it unwind into the CLR.
        var error = Assert.Throws<AbyssException>(() =>
        {
            uint id;
            unsafe
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_component_register(world.Handle, "Misaligned", 12, 8, &id),
                    "abyss_component_register");
            }
        });

        Assert.Equal(AbyssStatus.InvalidLayout, error.Status);
        Assert.Contains("align", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MarkChangedSucceedsOnResolvedQueriesAndFailsOnStaleOnes()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(32, position);

        using var query = world.CreateQuery(position.Write());
        query.Resolve();
        query.MarkChanged();

        world.Spawn(1, position);
        var error = Assert.Throws<AbyssException>(query.MarkChanged);
        Assert.Equal(AbyssStatus.StalePointers, error.Status);
    }

    [Fact]
    public void DisposedWorldsRefuseFurtherUse()
    {
        var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(1, position);
        world.Dispose();

        Assert.Throws<ObjectDisposedException>(() => world.Spawn(1, position));
        Assert.Throws<ObjectDisposedException>(() => world.EntityCount);

        // Double dispose is harmless.
        world.Dispose();
    }

    [Fact]
    public void MultipleWorldsAreIndependent()
    {
        using var first = World.Create();
        using var second = World.Create();

        var firstPosition = first.RegisterComponent<Position>();
        var secondPosition = second.RegisterComponent<Position>();

        first.Spawn(5, firstPosition);
        second.Spawn(9, secondPosition);

        Assert.Equal(5, first.EntityCount);
        Assert.Equal(9, second.EntityCount);
    }

    [Fact]
    public void ThreeComponentQueriesKeepColumnOrder()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();

        world.Spawn(16, position, velocity, health);

        // Deliberately not the registration order: columns follow the query's term order.
        using var query = world.CreateQuery(health.Write(), position.Write(), velocity.Read());
        Assert.Equal(3, query.ColumnCount);

        foreach (var chunk in query.Resolve())
        {
            Span<Health> healths = chunk.GetSpan<Health>(0);
            Span<Position> positions = chunk.GetSpan<Position>(1);
            ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(2);

            Assert.Equal(16, healths.Length);
            Assert.Equal(16, positions.Length);
            Assert.Equal(16, velocities.Length);

            for (int i = 0; i < healths.Length; i++)
            {
                healths[i] = new Health { Current = 50, Max = 100 };
            }
        }

        using var verification = world.CreateQuery(health.Read());
        foreach (var chunk in verification.Resolve())
        {
            foreach (var value in chunk.GetReadOnlySpan<Health>(0))
            {
                Assert.Equal(50, value.Current);
                Assert.Equal(100, value.Max);
            }
        }
    }

    [Fact]
    public void ZeroSizedMarkerComponentsAreSupported()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var player = world.RegisterComponent<PlayerTag>();

        world.Spawn(3, position, player);
        world.Spawn(5, position);

        using var players = world.CreateQuery(player.Read(), position.Read());
        Assert.Equal(3, players.Resolve().EntityCount);
    }

    /// <summary>A marker component with no data, the ECS equivalent of a boolean tag.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 1)]
    public struct PlayerTag;
}
