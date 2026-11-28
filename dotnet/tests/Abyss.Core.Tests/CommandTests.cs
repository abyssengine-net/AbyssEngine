using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers creating and removing entities at runtime from C#.
/// </summary>
/// <remarks>
/// The case that matters is spawning from <i>inside</i> a running system. A system holds raw
/// pointers into Bevy's storage, and spawning moves entities between tables, so doing it
/// immediately would invalidate the spans that system - and every concurrently running one - is
/// iterating. These tests check the deferral actually holds, not just that spawning works.
/// </remarks>
public sealed class CommandTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void SpawningCreatesEntitiesWithTheGivenValues()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var bullet = world.CreateArchetype(position, velocity);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(bullet, 3);

        Span<Position> positions = batch.GetSpan<Position>(0);
        Span<Velocity> velocities = batch.GetSpan<Velocity>(1);
        for (int i = 0; i < 3; i++)
        {
            positions[i] = new Position { X = i, Y = i * 2, Z = i * 3 };
            velocities[i] = new Velocity { X = -i, Y = 0, Z = 0 };
        }

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(3, outcome.Spawned);
        Assert.Equal(3, world.EntityCount);

        using var query = world.CreateQuery(position.Read(), velocity.Read());
        using var chunks = query.Resolve();
        ReadOnlySpan<Position> stored = chunks[0].GetReadOnlySpan<Position>(0);
        ReadOnlySpan<Velocity> storedVelocity = chunks[0].GetReadOnlySpan<Velocity>(1);

        Assert.Equal(3, stored.Length);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(i, stored[i].X);
            Assert.Equal(i * 2, stored[i].Y);
            Assert.Equal(i * 3, stored[i].Z);
            Assert.Equal(-i, storedVelocity[i].X);
        }
    }

    [Fact]
    public void ComponentsLeftUntouchedAreCreatedZeroed()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var archetype = world.CreateArchetype(position, velocity);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(archetype, 2);
        batch.GetSpan<Position>(0).Fill(new Position { X = 5f, Y = 5f, Z = 5f });
        // Velocity deliberately left alone.

        world.Apply(commands);

        using var query = world.CreateQuery(velocity.Read());
        using var chunks = query.Resolve();
        foreach (var v in chunks[0].GetReadOnlySpan<Velocity>(0))
        {
            Assert.Equal(0f, v.X);
            Assert.Equal(0f, v.Y);
        }
    }

    [Fact]
    public void DespawningRemovesEntities()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(5, position);

        ulong[] ids;
        using (var query = world.CreateQuery(position.Read()))
        {
            using var chunks = query.Resolve();
            ids = chunks[0].Entities.ToArray();
        }

        var commands = world.CreateCommandBuffer();
        commands.Despawn(ids.AsSpan(0, 2));

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(2, outcome.Despawned);
        Assert.Equal(3, world.EntityCount);
    }

    /// <summary>
    /// Two systems independently deciding the same thing should die is ordinary gameplay, so a
    /// repeated id is skipped rather than reported as an error.
    /// </summary>
    [Fact]
    public void DespawningTheSameEntityTwiceIsHarmless()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(3, position);

        ulong first;
        using (var query = world.CreateQuery(position.Read()))
        {
            using var chunks = query.Resolve();
            first = chunks[0].Entities[0];
        }

        var commands = world.CreateCommandBuffer();
        commands.Despawn(first);
        commands.Despawn(first);

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(1, outcome.Despawned);
        Assert.Equal(2, world.EntityCount);
    }

    [Fact]
    public void AnEmptyBufferDoesNothing()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        var commands = world.CreateCommandBuffer();
        Assert.True(commands.IsEmpty);

        Assert.Equal(default, world.Apply(commands));
        Assert.Equal(4, world.EntityCount);
    }

    [Fact]
    public void ApplyingClearsTheBuffer()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        commands.Spawn(archetype, 2);
        Assert.Equal(1, commands.Count);

        world.Apply(commands);
        Assert.True(commands.IsEmpty);

        // Applying again must not re-create anything.
        world.Apply(commands);
        Assert.Equal(2, world.EntityCount);
    }

    // -----------------------------------------------------------------------------------------
    // From inside systems, which is the case that actually needed deferral
    // -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SystemsCanSpawnWhileIterating(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var archetype = world.CreateArchetype(position, velocity);

        world.Spawn(4, position, velocity);

        using var schedule = new Schedule(world);
        schedule.Add("Spawner", [position.Read()], context =>
        {
            // Iterating and recording a spawn at the same time: the spans below stay valid
            // precisely because the spawn is deferred.
            int seen = 0;
            foreach (var chunk in context.Chunks)
            {
                seen += chunk.GetReadOnlySpan<Position>(0).Length;
            }

            var batch = context.Commands.Spawn(archetype, 1);
            batch.GetSpan<Position>(0)[0] = new Position { X = seen };
        }, structural: StructuralAccess.Using(archetype));

        schedule.Run(Dt);
        Assert.Equal(5, world.EntityCount);

        // The second frame sees the entity the first one created.
        if (parallel)
        {
            schedule.RunParallel(Dt);
        }
        else
        {
            schedule.Run(Dt);
        }

        Assert.Equal(6, world.EntityCount);
    }

    /// <summary>
    /// The point of deferring: the spans a system is holding must stay valid across a recorded
    /// spawn. If commands were applied immediately this would throw on stale pointers.
    /// </summary>
    [Fact]
    public void SpansStayValidAfterRecordingASpawn()
    {
        using var world = World.Create();
        world.BorrowChecking = true;

        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(8, position);

        bool completed = false;

        using var schedule = new Schedule(world);
        schedule.Add("Mutator", [position.Write()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                Span<Position> positions = chunk.GetSpan<Position>(0);

                context.Commands.Spawn(archetype, 16);

                // Still writing through the span taken before the spawn was recorded.
                for (int i = 0; i < positions.Length; i++)
                {
                    positions[i].X += 1f;
                }
            }

            completed = true;
        }, structural: StructuralAccess.Using(archetype));

        schedule.Run(Dt);

        Assert.True(completed, "the system must finish without its spans going stale");
        Assert.Equal(24, world.EntityCount);
    }

    [Fact]
    public void SystemsCanDespawnWhatTheyIterate()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(10, position);

        using var schedule = new Schedule(world);
        schedule.Add("Reaper", [position.Read()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                ReadOnlySpan<Position> positions = chunk.GetReadOnlySpan<Position>(0);
                ReadOnlySpan<ulong> entities = chunk.Entities;

                for (int i = 0; i < positions.Length; i++)
                {
                    if (i % 2 == 0)
                    {
                        context.Commands.Despawn(entities[i]);
                    }
                }
            }
        }, structural: StructuralAccess.None.AndDespawn);

        schedule.Run(Dt);
        Assert.Equal(5, world.EntityCount);

        schedule.Run(Dt);
        Assert.Equal(2, world.EntityCount);
    }

    /// <summary>
    /// Parallel systems each record into their own buffer, and buffers are applied in execution
    /// order - so a parallel frame must create exactly what a sequential one does.
    /// </summary>
    [Fact]
    public void ParallelSpawningMatchesSequential()
    {
        static int Run(bool parallel)
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            var health = world.RegisterComponent<Health>();

            var fromPosition = world.CreateArchetype(position);
            var fromHealth = world.CreateArchetype(health);

            world.Spawn(4, position, velocity, health);

            using var schedule = new Schedule(world);
            schedule.Add(
                "A",
                [position.Write()],
                context => context.Commands.Spawn(fromPosition, 2),
                structural: StructuralAccess.Using(fromPosition));
            schedule.Add(
                "B",
                [health.Write()],
                context => context.Commands.Spawn(fromHealth, 3),
                structural: StructuralAccess.Using(fromHealth));

            for (int frame = 0; frame < 5; frame++)
            {
                if (parallel)
                {
                    schedule.RunParallel(Dt);
                }
                else
                {
                    schedule.Run(Dt);
                }
            }

            return world.EntityCount;
        }

        Assert.Equal(Run(parallel: false), Run(parallel: true));
        Assert.Equal(4 + (5 * 5), Run(parallel: false));
    }

    // -----------------------------------------------------------------------------------------
    // Validation
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// The empty set is an archetype: what it spawns carries nothing yet, as a scene's entity does
    /// whose every component is Bevy's own and is added afterwards.
    /// </summary>
    [Fact]
    public void AnEmptyArchetypeSpawnsEntitiesCarryingNothing()
    {
        using var world = World.Create();
        Archetype empty = world.CreateArchetype();

        var commands = world.CreateCommandBuffer();
        ulong[] made = commands.Spawn(empty, 2).Entities.ToArray();
        world.Apply(commands);

        Assert.All(made, entity => Assert.Empty(world.ComponentsOf(entity)));
    }

    [Fact]
    public void ADuplicatedComponentInAnArchetypeIsRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        var error = Assert.Throws<AbyssException>(() => world.CreateArchetype(position, position));
        Assert.Equal(AbyssStatus.DuplicateQueryTerm, error.Status);
    }

    [Fact]
    public void AResourceCannotBeUsedInAnArchetype()
    {
        using var world = World.Create();
        var gravity = world.RegisterResource<Gravity>();

        var error = Assert.Throws<AbyssException>(
            () => world.CreateArchetype(new ComponentId(gravity.Id.Value)));
        Assert.Equal(AbyssStatus.NotAComponent, error.Status);
    }

    [Fact]
    public void ColumnsWithDifferentAlignmentsRoundTrip()
    {
        using var world = World.Create();
        var flag = world.RegisterComponent<Flag>();
        var wide = world.RegisterComponent<Wide>();

        // Flag is one byte, so Wide's column cannot start packed against it.
        var archetype = world.CreateArchetype(flag, wide);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(archetype, 3);
        Span<Flag> flags = batch.GetSpan<Flag>(0);
        Span<Wide> wides = batch.GetSpan<Wide>(1);

        for (int i = 0; i < 3; i++)
        {
            flags[i] = new Flag { Value = (byte)(i + 1) };
            wides[i] = new Wide { A = i * 100, B = i * 200 };
        }

        world.Apply(commands);

        using var query = world.CreateQuery(flag.Read(), wide.Read());
        using var chunks = query.Resolve();
        ReadOnlySpan<Flag> storedFlags = chunks[0].GetReadOnlySpan<Flag>(0);
        ReadOnlySpan<Wide> storedWides = chunks[0].GetReadOnlySpan<Wide>(1);

        for (int i = 0; i < 3; i++)
        {
            Assert.Equal((byte)(i + 1), storedFlags[i].Value);
            Assert.Equal(i * 100, storedWides[i].A);
            Assert.Equal(i * 200, storedWides[i].B);
        }
    }

    [Fact]
    public void SpanIndicesOutsideTheArchetypeAreRejected()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(archetype, 1);

        bool rejected = false;
        try
        {
            _ = batch.GetSpan<Position>(1);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejected = true;
        }

        Assert.True(rejected);
    }

    // -----------------------------------------------------------------------------------------
    // Entity ids, available before the command is applied
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// The ids handed out at record time must be the ids the entities actually get. Anything else
    /// would make a stored handle point at a different entity, or at none.
    /// </summary>
    [Fact]
    public void ReservedIdsBecomeTheSpawnedEntities()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        var batch = commands.Spawn(archetype, 4);

        ulong[] promised = batch.Entities.ToArray();
        Assert.Equal(4, promised.Length);
        Assert.Equal(4, promised.Distinct().Count());
        Assert.All(promised, id => Assert.NotEqual(0ul, id));

        world.Apply(commands);

        using var query = world.CreateQuery(position.Read());
        using var chunks = query.Resolve();
        ulong[] actual = chunks[0].Entities.ToArray();

        Assert.Equal(promised.Order(), actual.Order());
    }

    /// <summary>
    /// The case this exists for: a system creates something and stores a reference to it during
    /// the same frame, which is what parenting and any spawn-then-link pattern needs.
    /// </summary>
    [Fact]
    public void ASystemCanReferenceWhatItJustSpawned()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(1, position);

        var recorded = new List<ulong>();

        using var schedule = new Schedule(world);
        schedule.Add("Spawner", [position.Read()], context =>
        {
            var batch = context.Commands.Spawn(archetype, 2);

            // Usable immediately, before the entities exist.
            foreach (ulong id in batch.Entities)
            {
                recorded.Add(id);
            }
        }, structural: StructuralAccess.Using(archetype));

        schedule.Run(1f / 60f);

        Assert.Equal(2, recorded.Count);

        using var query = world.CreateQuery(position.Read());
        using var chunks = query.Resolve();
        ulong[] live = chunks[0].Entities.ToArray();

        Assert.All(recorded, id => Assert.Contains(id, live));
    }

    /// <summary>
    /// Abandoning a recorded spawn must leave the buffer usable and keep producing valid ids.
    /// </summary>
    /// <remarks>
    /// Deliberately does not assert that the ids come back. Releasing was expected to return them
    /// to the allocator, and measurement showed it does not - see <c>command::release</c> in the
    /// Rust core. Abandoning a spawn therefore consumes entity indices; that is recorded as a
    /// known gap rather than asserted away here.
    /// </remarks>
    [Fact]
    public void AbandoningASpawnLeavesTheBufferUsable()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        var seen = new HashSet<ulong>();

        for (int cycle = 0; cycle < 20; cycle++)
        {
            foreach (ulong id in commands.Spawn(archetype, 8).Entities)
            {
                Assert.NotEqual(0ul, id);
                Assert.True(seen.Add(id), $"cycle {cycle} reissued a live id");
            }

            commands.Clear();
            Assert.True(commands.IsEmpty);
            seen.Clear();
        }

        // And the buffer still works afterwards.
        commands.Spawn(archetype, 3);
        Assert.Equal(3, world.Apply(commands).Spawned);
    }

    [Fact]
    public void ReservedIdsAreDistinctAcrossSeveralCommands()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        var all = new List<ulong>();

        for (int i = 0; i < 5; i++)
        {
            all.AddRange(commands.Spawn(archetype, 3).Entities.ToArray());
        }

        Assert.Equal(15, all.Count);
        Assert.Equal(15, all.Distinct().Count());

        world.Apply(commands);
        Assert.Equal(15, world.EntityCount);
    }

    /// <summary>
    /// Spawning and despawning in one buffer works, and the ids of things created this frame can
    /// be removed next frame like any other.
    /// </summary>
    [Fact]
    public void SpawnedEntitiesCanBeDespawnedByTheirRecordedIds()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        ulong[] created = commands.Spawn(archetype, 6).Entities.ToArray();
        world.Apply(commands);

        Assert.Equal(6, world.EntityCount);

        commands.Despawn(created.AsSpan(0, 4));
        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(4, outcome.Despawned);
        Assert.Equal(2, world.EntityCount);
    }

    /// <summary>
    /// The point of add: what a thing <i>is</i> can change during play. An entity created without
    /// a component can gain one and start matching queries it could not match before.
    /// </summary>
    [Fact]
    public void AddingGivesAnEntityAComponentItDidNotHave()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var moving = world.CreateArchetype(velocity);

        world.Spawn(4, position);
        ulong[] ids = EntitiesOf(world, position.Read());

        var commands = world.CreateCommandBuffer();
        var batch = commands.AddComponents(moving, ids.AsSpan(0, 2));
        batch.GetSpan<Velocity>(0).Fill(new Velocity { X = 3f, Y = 0f, Z = 0f });

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(2, outcome.Added);
        Assert.Equal(4, world.EntityCount);

        using var query = world.CreateQuery(position.Read(), velocity.Read());
        using var chunks = query.Resolve();

        ReadOnlySpan<Velocity> velocities = chunks[0].GetReadOnlySpan<Velocity>(1);
        Assert.Equal(2, velocities.Length);
        Assert.All(velocities.ToArray(), v => Assert.Equal(3f, v.X));
    }

    /// <summary>
    /// Gameplay wants to say "make sure this thing is stunned for two seconds" without first
    /// asking whether it already is, so an add overwrites rather than failing.
    /// </summary>
    [Fact]
    public void AddingAComponentTheEntityAlreadyHasOverwritesIt()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        var hurt = world.CreateArchetype(health);

        world.Spawn(2, position, health);
        ulong[] ids = EntitiesOf(world, position.Read());

        var commands = world.CreateCommandBuffer();
        commands.AddComponents(hurt, ids).GetSpan<Health>(0)
            .Fill(new Health { Current = 7, Max = 9 });

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(2, outcome.Added);

        using var query = world.CreateQuery(health.Read());
        using var chunks = query.Resolve();
        Assert.All(
            chunks[0].GetReadOnlySpan<Health>(0).ToArray(),
            h => Assert.Equal(7, h.Current));
    }

    [Fact]
    public void RemovingTakesAComponentAwayWithoutRemovingTheEntity()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var moving = world.CreateArchetype(velocity);

        world.Spawn(5, position, velocity);
        ulong[] ids = EntitiesOf(world, position.Read());

        var commands = world.CreateCommandBuffer();
        commands.RemoveComponents(moving, ids.AsSpan(0, 3));

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(3, outcome.Removed);
        Assert.Equal(5, world.EntityCount);

        using var stillMoving = world.CreateQuery(velocity.Read());
        using var chunks = stillMoving.Resolve();
        Assert.Equal(2, chunks[0].Count);

        // The entities are still there, they simply stopped matching.
        Assert.Equal(5, EntitiesOf(world, position.Read()).Length);
    }

    /// <summary>
    /// Removing a component an entity does not have is ignored. Two systems independently
    /// deciding a thing should stop being stunned is ordinary gameplay, not an error.
    /// </summary>
    [Fact]
    public void RemovingAComponentTheEntityLacksIsHarmless()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var moving = world.CreateArchetype(velocity);

        world.Spawn(2, position);
        ulong[] ids = EntitiesOf(world, position.Read());

        var commands = world.CreateCommandBuffer();
        commands.RemoveComponents(moving, ids);
        commands.RemoveComponents(moving, ids);

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(4, outcome.Removed);
        Assert.Equal(2, world.EntityCount);
    }

    /// <summary>
    /// An entity something else destroyed earlier in the same frame is skipped, not an error.
    /// </summary>
    /// <remarks>
    /// This is the case the strict/tolerant split exists for. A spawn's ids came from the engine,
    /// so a bad one is a bug and rejects the buffer; these ids the caller found in a query, and
    /// whether the entity survives until the buffer applies is not something it controls.
    /// </remarks>
    [Fact]
    public void EditsToEntitiesThatDiedThisFrameAreSkipped()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var moving = world.CreateArchetype(velocity);

        world.Spawn(3, position);
        ulong[] ids = EntitiesOf(world, position.Read());

        var commands = world.CreateCommandBuffer();
        commands.Despawn(ids.AsSpan(0, 2));
        commands.AddComponents(moving, ids).GetSpan<Velocity>(0)
            .Fill(new Velocity { X = 1f, Y = 1f, Z = 1f });

        CommandOutcome outcome = world.Apply(commands);

        Assert.Equal(2, outcome.Despawned);
        Assert.Equal(1, outcome.Added);
        Assert.Equal(1, world.EntityCount);
    }

    /// <summary>
    /// The end-to-end case: a system changes the shape of the very entities it is iterating, which
    /// only works because the change is deferred past the point where its spans are live.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SystemsCanRetagWhatTheyIterate(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        var dying = world.CreateArchetype(health);
        var moving = world.CreateArchetype(velocity);

        world.Spawn(8, position, velocity);

        using var schedule = new Schedule(world);
        schedule.Add("Wound", [position.Read(), velocity.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                ReadOnlySpan<ulong> entities = chunk.Entities;

                // Half stop moving and start dying; the spans above stay valid throughout,
                // because nothing has actually changed yet.
                for (int i = 0; i < entities.Length; i += 2)
                {
                    ulong entity = entities[i];
                    context.Commands.RemoveComponents(moving, entity);
                    context.Commands.AddComponents(dying, new ReadOnlySpan<ulong>(in entity))
                        .GetSpan<Health>(0)[0] = new Health { Current = 1, Max = 10 };
                }
            }
        }, structural: StructuralAccess.Using(moving, dying));

        if (parallel)
        {
            schedule.RunParallel(Dt);
        }
        else
        {
            schedule.Run(Dt);
        }

        Assert.Equal(8, world.EntityCount);

        using var wounded = world.CreateQuery(health.Read());
        using var woundedChunks = wounded.Resolve();
        Assert.Equal(4, woundedChunks[0].Count);
        Assert.All(
            woundedChunks[0].GetReadOnlySpan<Health>(0).ToArray(),
            h => Assert.Equal(1, h.Current));

        using var moved = world.CreateQuery(velocity.Read());
        using var movedChunks = moved.Resolve();
        Assert.Equal(4, movedChunks[0].Count);
    }

    /// <summary>Every entity matched by <paramref name="term"/>, in table order.</summary>
    private static ulong[] EntitiesOf(World world, QueryTerm term)
    {
        using var query = world.CreateQuery(term);
        using var chunks = query.Resolve();

        List<ulong> ids = [];
        foreach (var chunk in chunks)
        {
            ids.AddRange(chunk.Entities.ToArray());
        }

        return [.. ids];
    }

    // -----------------------------------------------------------------------------------------
    // Structural access: a system may only restructure what it declared
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// The hole this closes. A system's declaration is what every later check trusts, and commands
    /// let it change which queries an entity matches without naming any of the components
    /// involved.
    /// </summary>
    [Fact]
    public void ASystemCannotSpawnAnArchetypeItDidNotDeclare()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(2, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Sneaky", [position.Read()], context => context.Commands.Spawn(archetype, 1));

        schedule.Run(Dt);

        // Reported like any other system failure, and the world is unchanged.
        var failure = Assert.Single(failures);
        Assert.IsType<InvalidOperationException>(failure.Exception);
        Assert.Contains("Sneaky", failure.Exception.Message);
        Assert.Contains("did not declare", failure.Exception.Message);
        Assert.Equal(2, world.EntityCount);
    }

    [Fact]
    public void DeclaringTheArchetypePermitsIt()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(2, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add(
            "Spawner",
            [position.Read()],
            context => context.Commands.Spawn(archetype, 1),
            structural: StructuralAccess.Using(archetype));

        schedule.Run(Dt);

        Assert.Empty(failures);
        Assert.Equal(3, world.EntityCount);
    }

    /// <summary>
    /// Declaring one archetype does not quietly permit another, which is the whole point - the
    /// check has to be about the components involved rather than about using commands at all.
    /// </summary>
    [Fact]
    public void DeclaringOneArchetypeDoesNotPermitAnother()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();
        var declared = world.CreateArchetype(position);
        var undeclared = world.CreateArchetype(health);
        world.Spawn(2, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add(
            "Spawner",
            [position.Read()],
            context => context.Commands.Spawn(undeclared, 1),
            structural: StructuralAccess.Using(declared));

        schedule.Run(Dt);

        Assert.Single(failures);
        Assert.Equal(2, world.EntityCount);
    }

    /// <summary>
    /// Despawn and reparent name no archetype, so they are declared separately rather than being
    /// swept in by any archetype at all.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DespawningNeedsItsOwnDeclaration(bool declared)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(4, position);

        var failures = new List<SystemFailure>();

        // The archetype is declared either way; only the despawn permission varies.
        StructuralAccess access = declared
            ? StructuralAccess.Using(archetype).AndDespawn
            : StructuralAccess.Using(archetype);

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Reaper", [position.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                context.Commands.Despawn(chunk.Entities[0]);
            }
        }, structural: access);

        schedule.Run(Dt);

        Assert.Equal(declared ? 0 : 1, failures.Count);
        Assert.Equal(declared ? 3 : 4, world.EntityCount);
    }

    [Fact]
    public void ReparentingNeedsItsOwnDeclaration()
    {
        using var world = World.Create();
        var transform = world.Transform();
        world.Spawn(2, transform.Id);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Parenter", [transform.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                context.Commands.SetParent(chunk.Entities[1], chunk.Entities[0]);
            }
        });

        schedule.Run(Dt);

        var failure = Assert.Single(failures);
        Assert.Contains("a reparent", failure.Exception.Message);
    }

    /// <summary>
    /// The escape hatch still works, and says so at the call site.
    /// </summary>
    [Fact]
    public void EverythingOptsOutOfTheCheck()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);
        world.Spawn(2, position);

        var failures = new List<SystemFailure>();

        using var schedule = new Schedule(world);
        schedule.SystemFailed = failures.Add;
        schedule.Add("Anything", [position.Read()], context =>
        {
            context.Commands.Spawn(archetype, 1);
            context.Commands.Despawn(context.Chunks[0].Entities[0]);
        }, structural: StructuralAccess.Everything);

        schedule.Run(Dt);

        Assert.Empty(failures);
        Assert.Equal(2, world.EntityCount);
    }

    /// <summary>
    /// The ad-hoc buffer has no system whose declaration it could be held to, so it is
    /// unrestricted - the same standing the raw query API has against the conflict analysis.
    /// </summary>
    [Fact]
    public void AnAdHocBufferIsUnrestricted()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var archetype = world.CreateArchetype(position);

        var commands = world.CreateCommandBuffer();
        commands.Spawn(archetype, 3);

        Assert.Equal(3, world.Apply(commands).Spawned);
    }

    /// <summary>One byte, to force the next column to be realigned.</summary>
    public struct Flag
    {
        public byte Value;
    }

    /// <summary>Eight-byte aligned, so it cannot follow <see cref="Flag"/> packed.</summary>
    public struct Wide
    {
        public long A;
        public long B;
    }
}
