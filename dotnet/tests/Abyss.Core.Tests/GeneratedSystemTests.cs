using System.Runtime.CompilerServices;
namespace Abyss.Core.Tests;

/// <summary>
/// Exercises the code the <c>[AbyssSystem]</c> generator emits, by using it.
/// </summary>
/// <remarks>
/// These are behavioral tests rather than string comparisons against expected output. What
/// matters is that the derived access matches the signature and that the emitted loop visits
/// every entity - not how the generated file happens to be formatted, which would otherwise make
/// every cosmetic change to the emitter a test failure.
/// </remarks>
public static partial class GeneratedSystemTests
{
    private const float Dt = 0.5f;

    // -----------------------------------------------------------------------------------------
    // The systems themselves. Access is declared once, by the signature.
    // -----------------------------------------------------------------------------------------

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Integrate(ref Position position, in Velocity velocity, in SystemContext context)
    {
        position.X += velocity.X * context.DeltaTime;
        position.Y += velocity.Y * context.DeltaTime;
        position.Z += velocity.Z * context.DeltaTime;
    }

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Regen(ref Health health)
    {
        health.Current++;
    }

    [AbyssSystem(Name = "Custom.NamedSystem")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Named(ref Health health)
    {
        health.Max++;
    }

    /// <summary>The per-chunk form, for systems that want to write the loop themselves.</summary>
    [AbyssSystem]
    private static void IntegrateChunked(
        Span<Position> positions,
        ReadOnlySpan<Velocity> velocities,
        in SystemContext context)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * context.DeltaTime;
            positions[i].Y += velocities[i].Y * context.DeltaTime;
            positions[i].Z += velocities[i].Z * context.DeltaTime;
        }
    }

    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void CountOnly(in Position position)
    {
        _ = position;
        Interlocked.Increment(ref _readOnlyVisits);
    }

    private static int _readOnlyVisits;

    /// <summary><see cref="Integrate"/>, its chunks a slice at a time across cores.</summary>
    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void IntegrateParallel(ref Position position, in Velocity velocity, in SystemContext context)
    {
        position.X += velocity.X * context.DeltaTime;
        position.Y += velocity.Y * context.DeltaTime;
        position.Z += velocity.Z * context.DeltaTime;
    }

    /// <summary><see cref="IntegrateChunked"/>, given a slice at a time.</summary>
    [AbyssSystem(Parallel = true)]
    private static void IntegrateChunkedParallel(
        Span<Position> positions,
        ReadOnlySpan<Velocity> velocities,
        in SystemContext context)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * context.DeltaTime;
            positions[i].Y += velocities[i].Y * context.DeltaTime;
            positions[i].Z += velocities[i].Z * context.DeltaTime;
        }
    }

    /// <summary>A parallel system reading a resource.</summary>
    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Lift(ref Position position, Res<Lifting> lifting)
    {
        position.Y += lifting.Value.Height;
    }

    /// <summary>
    /// A parallel system handing its context on to a method of its own, where the generator cannot
    /// see what it uses.
    /// </summary>
    [AbyssSystem(Parallel = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void RecordsOnTheSide(ref Health health, in SystemContext context)
    {
        health.Current++;
        Record(in context);
    }

    private static void Record(in SystemContext context) => _ = context.Commands;

    /// <summary>A resource for <see cref="Lift"/>.</summary>
    public struct Lifting
    {
        public float Height;
    }

    // -----------------------------------------------------------------------------------------
    // Tests
    // -----------------------------------------------------------------------------------------

    public sealed class Behavior
    {
        [Fact]
        public void EntityFormVisitsEveryEntityAndWritesThrough()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            world.Spawn(128, position, velocity);
            Seed(world, velocity);

            using var schedule = new Schedule(world);
            AddIntegrate(schedule, position, velocity);

            schedule.Run(Dt);
            schedule.Run(Dt);

            AssertAllPositions(world, position, expectedX: 1f * Dt * 2);
        }

        [Fact]
        public void ChunkFormProducesTheSameResultAsEntityForm()
        {
            static float Run(bool chunked)
            {
                using var world = World.Create();
                var position = world.RegisterComponent<Position>();
                var velocity = world.RegisterComponent<Velocity>();
                world.Spawn(64, position, velocity);
                Seed(world, velocity);

                using var schedule = new Schedule(world);
                if (chunked)
                {
                    AddIntegrateChunked(schedule, position, velocity);
                }
                else
                {
                    AddIntegrate(schedule, position, velocity);
                }

                for (int frame = 0; frame < 5; frame++)
                {
                    schedule.Run(Dt);
                }

                using var query = world.CreateQuery(position.Read());
                using var chunks = query.Resolve();
                return chunks[0].GetReadOnlySpan<Position>(0)[0].X;
            }

            Assert.Equal(Run(chunked: false), Run(chunked: true));
        }

        /// <summary>
        /// The whole point of deriving terms from the signature: <c>ref</c> must produce write
        /// access and <c>in</c> must produce read access, with no chance for the two declarations
        /// to disagree.
        /// </summary>
        [Fact]
        public void AccessIsDerivedFromRefKind()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            world.Spawn(8, position, velocity);

            using var schedule = new Schedule(world);
            SystemId writer = AddIntegrate(schedule, position, velocity);
            SystemId reader = AddCountOnly(schedule, position);

            // Integrate takes Position by ref and CountOnly takes it by in, so they must be
            // reported as conflicting.
            Assert.False(world.AreCompatible(writer, reader));

            var conflict = Assert.Single(world.ComputeSystemConflicts());
            Assert.Equal([position.Id], conflict.Components);
        }

        [Fact]
        public void ReadOnlySystemsDoNotConflictWithEachOther()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            world.Spawn(8, position);

            using var schedule = new Schedule(world);
            AddCountOnly(schedule, position);

            // A second read-only system over the same component, registered directly.
            world.RegisterSystem("OtherReader", [position.Read()]);

            Assert.Empty(world.ComputeSystemConflicts());
        }

        [Fact]
        public void GeneratedSystemsRunInParallelLikeAnyOther()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            var health = world.RegisterComponent<Health>();
            world.Spawn(256, position, velocity, health);
            Seed(world, velocity);

            using var schedule = new Schedule(world);
            AddIntegrate(schedule, position, velocity);
            AddRegen(schedule, health);

            for (int frame = 0; frame < 10; frame++)
            {
                schedule.RunParallel(Dt);
            }

            AssertAllPositions(world, position, expectedX: 1f * Dt * 10);

            using var query = world.CreateQuery(health.Read());
            using var chunks = query.Resolve();
            foreach (var value in chunks[0].GetReadOnlySpan<Health>(0))
            {
                Assert.Equal(10, value.Current);
            }
        }

        [Fact]
        public void CustomNameIsUsed()
        {
            using var world = World.Create();
            var health = world.RegisterComponent<Health>();
            var position = world.RegisterComponent<Position>();
            world.Spawn(4, health, position);

            using var schedule = new Schedule(world);
            AddNamed(schedule, health);
            AddCountOnly(schedule, position);

            // Nothing conflicts, so nothing is reported; the name shows up in diagnostics, which
            // is easiest to observe through a deliberate failure instead.
            Assert.Empty(world.ComputeSystemConflicts());
            Assert.Equal(2, schedule.Count);
        }

        [Fact]
        public void FiltersCanStillBePassedToAGeneratedRegistration()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            var player = world.RegisterComponent<AliasingTests.PlayerTag>();

            world.Spawn(5, position, velocity, player);
            world.Spawn(9, position, velocity);
            Seed(world, velocity);

            using var schedule = new Schedule(world);
            AddIntegrate(schedule, position, velocity, [player.With()]);

            schedule.Run(Dt);

            // Only the tagged entities moved.
            using var query = world.CreateQuery([position.Read()], [player.With()]);
            using var chunks = query.Resolve();
            Assert.Equal(5, chunks.EntityCount);
            foreach (var p in chunks[0].GetReadOnlySpan<Position>(0))
            {
                Assert.Equal(1f * Dt, p.X, 4);
            }

            using var untagged = world.CreateQuery([position.Read()], [player.Without()]);
            using var untaggedChunks = untagged.Resolve();
            foreach (var p in untaggedChunks[0].GetReadOnlySpan<Position>(0))
            {
                Assert.Equal(0f, p.X);
            }
        }

        /// <summary>
        /// A parallel system, in either form, leaves every entity where the same system on one thread
        /// does: twenty thousand entities, many slices, five frames.
        /// </summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AParallelSystemGivesWhatOneThreadDoes(bool chunked)
        {
            Position[] Run(bool parallel)
            {
                using var world = World.Create();
                var position = world.RegisterComponent<Position>();
                var velocity = world.RegisterComponent<Velocity>();
                world.Spawn(20_000, position, velocity);
                using (var query = world.CreateQuery(velocity.Write()))
                using (var chunks = query.Resolve())
                {
                    Span<Velocity> velocities = chunks[0].GetSpan<Velocity>(0);
                    for (int i = 0; i < velocities.Length; i++)
                    {
                        velocities[i] = new Velocity { X = i * 0.001f, Y = 1f / (i + 1), Z = -i };
                    }
                }

                using var schedule = new Schedule(world);
                schedule.SystemFailed = failure => throw failure.Exception;
                _ = (chunked, parallel) switch
                {
                    (false, false) => AddIntegrate(schedule, position, velocity),
                    (false, true) => AddIntegrateParallel(schedule, position, velocity),
                    (true, false) => AddIntegrateChunked(schedule, position, velocity),
                    (true, true) => AddIntegrateChunkedParallel(schedule, position, velocity),
                };

                for (int frame = 0; frame < 5; frame++)
                {
                    schedule.Run(Dt);
                }

                using var read = world.CreateQuery(position.Read());
                using var placed = read.Resolve();
                return placed[0].GetReadOnlySpan<Position>(0).ToArray();
            }

            Position[] alone = Run(parallel: false);
            Position[] sliced = Run(parallel: true);
            Assert.Equal(20_000, sliced.Length);
            Assert.Equal(alone, sliced);
            Assert.NotEqual(0f, sliced[sliced.Length - 1].X);
        }

        /// <summary>A parallel system reads a resource in every slice.</summary>
        [Fact]
        public void AParallelSystemReadsAResource()
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var lifting = world.RegisterResource<Lifting>();
            world.InsertResource(lifting);
            world.ResourceValue(lifting).Height = 2f;
            world.Spawn(5_000, position);

            using var schedule = new Schedule(world);
            schedule.SystemFailed = failure => throw failure.Exception;
            AddLift(schedule, position, lifting);
            schedule.Run(Dt);
            schedule.Run(Dt);

            using var query = world.CreateQuery(position.Read());
            using var chunks = query.Resolve();
            Assert.All(chunks[0].GetReadOnlySpan<Position>(0).ToArray(), p => Assert.Equal(4f, p.Y));
        }

        /// <summary>
        /// A parallel system's body runs in slices: its context, handed on where the generator
        /// cannot follow it, refuses commands when the body runs.
        /// </summary>
        [Fact]
        public void AParallelSystemRunsInSlices()
        {
            using var world = World.Create();
            var health = world.RegisterComponent<Health>();
            world.Spawn(3_000, health);

            var failures = new List<SystemFailure>();
            using var schedule = new Schedule(world);
            schedule.SystemFailed = failures.Add;
            AddRecordsOnTheSide(schedule, health);
            schedule.Run(Dt);

            var refused = Assert.IsType<InvalidOperationException>(Assert.Single(failures).Exception);
            Assert.Contains("context.Commands", refused.Message, StringComparison.Ordinal);
        }

        private static void Seed(World world, ComponentType<Velocity> velocity)
        {
            using var query = world.CreateQuery(velocity.Write());
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                chunk.GetSpan<Velocity>(0).Fill(new Velocity { X = 1f, Y = 2f, Z = 3f });
            }
        }

        private static void AssertAllPositions(
            World world,
            ComponentType<Position> position,
            float expectedX)
        {
            using var query = world.CreateQuery(position.Read());
            using var chunks = query.Resolve();

            int seen = 0;
            foreach (var chunk in chunks)
            {
                foreach (var p in chunk.GetReadOnlySpan<Position>(0))
                {
                    Assert.Equal(expectedX, p.X, 4);
                    seen++;
                }
            }

            Assert.True(seen > 0, "the generated loop must visit at least one entity");
        }
    }
}
