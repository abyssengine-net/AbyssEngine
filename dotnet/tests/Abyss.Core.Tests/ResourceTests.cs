using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

[StructLayout(LayoutKind.Sequential)]
public struct Gravity
{
    public float Strength;
}

[StructLayout(LayoutKind.Sequential)]
public struct FrameClock
{
    public double Elapsed;
    public long Ticks;
}

/// <summary>
/// Covers resources: singleton data with no entity attached.
/// </summary>
/// <remarks>
/// The subtlety worth testing is that Bevy stores a resource as a component on a hidden entity,
/// so resources and components share one id space. Several of these tests exist purely to pin the
/// boundary the engine draws on top of that - a resource must not be queryable as a component,
/// and must not show up in the entity count.
/// </remarks>
public static partial class ResourceTests
{
    [AbyssSystem(Name = "Resources.ApplyGravity")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyGravity(ref Velocity velocity, Res<Gravity> gravity, in SystemContext context)
    {
        velocity.Y -= gravity.Value.Strength * context.DeltaTime;
    }

    /// <summary>A system with no components at all - legitimate when it only touches resources.</summary>
    [AbyssSystem(Name = "Resources.AdvanceClock")]
    private static void AdvanceClock(ResMut<FrameClock> clock, in SystemContext context)
    {
        clock.Value.Elapsed += context.DeltaTime;
        clock.Value.Ticks++;
    }

    public sealed class Behavior
    {
        private const float Dt = 0.5f;

        [Fact]
        public void ResourcesStartZeroedAndWriteThrough()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();

            Assert.False(world.HasResource(gravity));
            world.InsertResource(gravity);
            Assert.True(world.HasResource(gravity));

            Assert.Equal(0f, world.ResourceValue(gravity).Strength);

            world.ResourceValue(gravity).Strength = 9.81f;

            // Fetched again, so this reads native storage rather than a copy.
            Assert.Equal(9.81f, world.ResourceValue(gravity).Strength);
        }

        /// <summary>
        /// A reference <see cref="World.ResourceValue{T}"/> gave is still the value after entities and
        /// other resources come and go and after a value is inserted over it: the value stays in place
        /// until the resource is removed.
        /// </summary>
        [Fact]
        public void AResourceStaysInPlaceUntilItIsRemoved()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);
            ref Gravity held = ref world.ResourceValue(gravity);

            world.Spawn(1000, world.RegisterComponent<Velocity>());
            var clock = world.RegisterResource<FrameClock>();
            world.InsertResource(clock);
            Assert.True(world.RemoveResource(clock));
            world.InsertResource(gravity);

            Assert.True(Unsafe.AreSame(ref held, ref world.ResourceValue(gravity)));
            held.Strength = 9.81f;
            Assert.Equal(9.81f, world.ResourceValue(gravity).Strength);
        }

        /// <summary>
        /// A type registered again under its name is the resource it was registered as, value and all,
        /// so a plugin built at every Play keeps one resource rather than one a Play; it is found by its
        /// type; and under another name it is another resource.
        /// </summary>
        [Fact]
        public void ATypeIsRegisteredAsAResourceOnce()
        {
            using var world = World.Create();
            Assert.Throws<InvalidOperationException>(() => world.Resource<Gravity>());

            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);
            world.ResourceValue(gravity).Strength = 9.81f;

            var again = world.RegisterResource<Gravity>();
            Assert.Equal(gravity.Id, again.Id);
            Assert.Equal(gravity.Id, world.Resource<Gravity>().Id);
            Assert.Equal(9.81f, world.ResourceValue(again).Strength);
            Assert.NotEqual(gravity.Id, world.RegisterResource<FrameClock>().Id);

            var moon = world.RegisterResource<Gravity>("Moon");
            Assert.NotEqual(gravity.Id, moon.Id);
            Assert.Equal(moon.Id, world.RegisterResource<Gravity>("Moon").Id);
            Assert.Equal(moon.Id, world.Resource<Gravity>("Moon").Id);
        }

        /// <summary>
        /// A resource whose value was taken away holds the value given it again - as Stop takes away
        /// the value a game gave a resource while it played, and the next Play gives it one again.
        /// </summary>
        [Fact]
        public void AResourceTakenAwayHoldsAValueGivenItAgain()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();

            for (int round = 0; round < 3; round++)
            {
                world.InsertResource(gravity);
                world.ResourceValue(gravity).Strength = round + 1f;

                Assert.True(world.HasResource(gravity), $"round {round}");
                Assert.Equal(round + 1f, world.ResourceValue(gravity).Strength);
                Assert.True(world.RemoveResource(gravity));
            }

            // Given one twice in a row, it is the second.
            world.InsertResource(gravity);
            world.InsertResource(gravity);
            Assert.True(world.HasResource(gravity));
            Assert.Equal(0f, world.ResourceValue(gravity).Strength);
        }

        [Fact]
        public void ReadingAnUninsertedResourceIsAnError()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();

            var error = Assert.Throws<AbyssException>(() => world.ResourceValue(gravity).Strength);
            Assert.Equal(AbyssStatus.ResourceNotInserted, error.Status);
        }

        /// <summary>
        /// Resources are entities underneath, so this is the boundary the engine has to draw for
        /// the count to mean what a game developer expects.
        /// </summary>
        [Fact]
        public void ResourcesDoNotCountAsEntities()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            var clock = world.RegisterResource<FrameClock>();
            world.InsertResource(gravity);
            world.InsertResource(clock);

            Assert.Equal(0, world.EntityCount);

            var position = world.RegisterComponent<Position>();
            world.Spawn(12, position);

            Assert.Equal(12, world.EntityCount);
        }

        /// <summary>
        /// Nothing in Bevy would stop a query selecting a resource - it would match the hidden
        /// entity holding it, silently.
        /// </summary>
        [Fact]
        public void AResourceCannotBeQueriedAsAComponent()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();

            var error = Assert.Throws<AbyssException>(
                () => world.CreateQuery(new ComponentType<Gravity>(gravity.Id.Value).Read()));

            Assert.Equal(AbyssStatus.NotAComponent, error.Status);
        }

        [Fact]
        public void RemovingAResourceWorksAndIsIdempotent()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);

            Assert.True(world.RemoveResource(gravity));
            Assert.False(world.HasResource(gravity));
            Assert.False(world.RemoveResource(gravity));
        }

        // ---------------------------------------------------------------------------------------
        // Conflict analysis
        // ---------------------------------------------------------------------------------------

        [Fact]
        public void TwoResourceWritersConflict()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);

            SystemId a = world.RegisterSystem("A", [], default, [gravity.Write()]);
            SystemId b = world.RegisterSystem("B", [], default, [gravity.Write()]);

            Assert.False(world.AreCompatible(a, b));
            Assert.Single(world.ComputeSystemConflicts());
        }

        [Fact]
        public void ResourceReadersDoNotConflict()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);

            world.RegisterSystem("A", [], default, [gravity.Read()]);
            world.RegisterSystem("B", [], default, [gravity.Read()]);

            Assert.Empty(world.ComputeSystemConflicts());
        }

        /// <summary>
        /// Resource and component access live in separate bitsets, which is what stops an id used
        /// as a resource by one system colliding with an unrelated component in another.
        /// </summary>
        [Fact]
        public void ResourceAndComponentAccessAreSeparate()
        {
            using var world = World.Create();
            var gravity = world.RegisterResource<Gravity>();
            var position = world.RegisterComponent<Position>();
            world.InsertResource(gravity);
            world.Spawn(4, position);

            SystemId writesResource = world.RegisterSystem("Resource", [], default, [gravity.Write()]);
            SystemId writesComponent = world.RegisterSystem("Component", [position.Write()]);

            Assert.True(world.AreCompatible(writesResource, writesComponent));
        }

        // ---------------------------------------------------------------------------------------
        // Through the scheduler and the generator
        // ---------------------------------------------------------------------------------------

        [Fact]
        public void GeneratedSystemsReadAndWriteResources()
        {
            using var world = World.Create();
            var velocity = world.RegisterComponent<Velocity>();
            var gravity = world.RegisterResource<Gravity>();
            var clock = world.RegisterResource<FrameClock>();

            world.Spawn(32, velocity);
            world.InsertResource(gravity);
            world.InsertResource(clock);
            world.ResourceValue(gravity).Strength = 10f;

            using var schedule = new Schedule(world);
            AddApplyGravity(schedule, velocity, gravity);
            AddAdvanceClock(schedule, clock);

            const int Frames = 4;
            for (int frame = 0; frame < Frames; frame++)
            {
                schedule.Run(Dt);
            }

            // The resource-only system ran once per frame even with no entities to iterate.
            Assert.Equal(Frames, world.ResourceValue(clock).Ticks);
            Assert.Equal(Dt * Frames, world.ResourceValue(clock).Elapsed, 4);

            using var query = world.CreateQuery(velocity.Read());
            using var chunks = query.Resolve();
            foreach (var v in chunks[0].GetReadOnlySpan<Velocity>(0))
            {
                Assert.Equal(-10f * Dt * Frames, v.Y, 3);
            }
        }

        [Fact]
        public void GeneratedResourceAccessIsDerivedFromTheWrapperType()
        {
            using var world = World.Create();
            var velocity = world.RegisterComponent<Velocity>();
            var gravity = world.RegisterResource<Gravity>();
            world.InsertResource(gravity);
            world.Spawn(4, velocity);

            using var schedule = new Schedule(world);

            // ApplyGravity takes Res<Gravity>, so it must register as a read.
            SystemId reader = AddApplyGravity(schedule, velocity, gravity);
            SystemId writer = world.RegisterSystem("Writer", [], default, [gravity.Write()]);

            Assert.False(world.AreCompatible(reader, writer));

            // And two Res<Gravity> readers must not conflict.
            SystemId otherReader = world.RegisterSystem("Reader", [], default, [gravity.Read()]);
            Assert.True(world.AreCompatible(reader, otherReader));
        }

        [Fact]
        public void ResourceSystemsRunInParallelWithComponentSystems()
        {
            using var world = World.Create();
            var velocity = world.RegisterComponent<Velocity>();
            var gravity = world.RegisterResource<Gravity>();
            var clock = world.RegisterResource<FrameClock>();

            world.Spawn(128, velocity);
            world.InsertResource(gravity);
            world.InsertResource(clock);
            world.ResourceValue(gravity).Strength = 1f;

            using var schedule = new Schedule(world);
            AddApplyGravity(schedule, velocity, gravity);
            AddAdvanceClock(schedule, clock);

            // Gravity is read, Clock is written, Velocity is written - nothing overlaps.
            schedule.Build();
            Assert.Equal(1, schedule.CriticalPathLength);

            for (int frame = 0; frame < 20; frame++)
            {
                schedule.RunParallel(Dt);
            }

            Assert.Equal(20, world.ResourceValue(clock).Ticks);
        }
    }
}
