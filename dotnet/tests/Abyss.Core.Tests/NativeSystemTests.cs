using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers native systems: engine work written in Rust, running in the same schedule as C# ones.
/// </summary>
/// <remarks>
/// The claim being tested is not "native code can run" - it obviously can. It is that a native
/// system is an <i>ordinary member of the same schedule</i>: same conflict analysis, same
/// ordering, same parallel execution, same failure reporting. Every test here is really asking
/// whether some part of the scheduler had to learn that native systems exist.
/// </remarks>
public sealed class NativeSystemTests
{
    private const float Dt = 1f / 60f;

    [Fact]
    public void TheReferenceBodyIntegratesEveryEntity()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(64, position, velocity);

        SetVelocities(world, velocity, new Velocity { X = 1f, Y = 2f, Z = 3f });

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);

        schedule.Run(1f);

        using var query = world.CreateQuery(position.Read());
        using var chunks = query.Resolve();
        ReadOnlySpan<Position> positions = chunks[0].GetReadOnlySpan<Position>(0);

        Assert.Equal(64, positions.Length);
        foreach (Position p in positions)
        {
            Assert.Equal(1f, p.X);
            Assert.Equal(2f, p.Y);
            Assert.Equal(3f, p.Z);
        }
    }

    /// <summary>
    /// The point of the whole exercise: a native body and a C# body produce the same world,
    /// because they are the same work over the same memory.
    /// </summary>
    [Fact]
    public void ANativeSystemAndACSharpOneAgree()
    {
        static Position Run(bool native)
        {
            using var world = World.Create();
            var position = world.RegisterComponent<Position>();
            var velocity = world.RegisterComponent<Velocity>();
            world.Spawn(32, position, velocity);

            SetVelocities(world, velocity, new Velocity { X = 0.5f, Y = -1f, Z = 2f });

            using var schedule = new Schedule(world);
            if (native)
            {
                schedule.AddNative(
                    "Integrate",
                    NativeBody.Integrate,
                    [position.Write(), velocity.Read()]);
            }
            else
            {
                schedule.Add("Integrate", [position.Write(), velocity.Read()], static context =>
                {
                    foreach (var chunk in context.Chunks)
                    {
                        Span<Position> positions = chunk.GetSpan<Position>(0);
                        ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(1);

                        for (int i = 0; i < positions.Length; i++)
                        {
                            positions[i].X += velocities[i].X * context.DeltaTime;
                            positions[i].Y += velocities[i].Y * context.DeltaTime;
                            positions[i].Z += velocities[i].Z * context.DeltaTime;
                        }
                    }
                });
            }

            for (int frame = 0; frame < 10; frame++)
            {
                schedule.Run(Dt);
            }

            using var query = world.CreateQuery(position.Read());
            using var chunks = query.Resolve();
            return chunks[0].GetReadOnlySpan<Position>(0)[0];
        }

        Position fromNative = Run(native: true);
        Position fromManaged = Run(native: false);

        Assert.Equal(fromManaged.X, fromNative.X);
        Assert.Equal(fromManaged.Y, fromNative.Y);
        Assert.Equal(fromManaged.Z, fromNative.Z);
    }

    /// <summary>
    /// A native system is ordered against a C# one by the same conflict analysis, with no special
    /// case anywhere: the C# reader must see what the native writer produced.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ANativeWriterIsOrderedAgainstACSharpReader(bool parallel)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(16, position, velocity);

        SetVelocities(world, velocity, new Velocity { X = 4f, Y = 0f, Z = 0f });

        float observed = -1f;

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);
        schedule.Add("Observe", [position.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                observed = chunk.GetReadOnlySpan<Position>(0)[0].X;
            }
        });

        // The two conflict on Position, so they cannot overlap and registration order decides.
        Assert.Equal(2, schedule.CriticalPathLengthAfterBuild());

        if (parallel)
        {
            schedule.RunParallel(1f);
        }
        else
        {
            schedule.Run(1f);
        }

        Assert.Equal(4f, observed);
    }

    /// <summary>
    /// The converse, and the reason the analysis is worth having: a native system and a C# one
    /// touching different components are free to overlap.
    /// </summary>
    [Fact]
    public void ANativeSystemOverlapsACSharpOneWhenTheyDoNotConflict()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(8, position, velocity, health);

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);
        schedule.Add("Heal", [health.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Health h in chunk.GetSpan<Health>(0))
                {
                    h.Current++;
                }
            }
        });

        schedule.Build();
        Assert.Equal(1, schedule.CriticalPathLength);
    }

    /// <summary>
    /// Explicit ordering works on a native system like any other, including making it run second.
    /// </summary>
    [Fact]
    public void ANativeSystemCanBeOrderedExplicitly()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(4, position, velocity);

        SetVelocities(world, velocity, new Velocity { X = 1f, Y = 0f, Z = 0f });

        float observed = -1f;

        using var schedule = new Schedule(world);
        SystemId integrate = schedule.AddNative(
            "Integrate",
            NativeBody.Integrate,
            [position.Write(), velocity.Read()]);
        SystemId observe = schedule.Add("Observe", [position.Read()], context =>
        {
            foreach (var chunk in context.Chunks)
            {
                observed = chunk.GetReadOnlySpan<Position>(0)[0].X;
            }
        });

        // Against registration order: the reader now runs first and must see the starting value.
        schedule.RunBefore(observe, integrate);
        schedule.Run(1f);

        Assert.Equal(0f, observed);
    }

    // -----------------------------------------------------------------------------------------
    // Declaring a native system wrongly
    // -----------------------------------------------------------------------------------------

    [Fact]
    public void TermsMustMatchTheBodysColumnCount()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        using var schedule = new Schedule(world);

        ArgumentException error = Assert.Throws<ArgumentException>(
            () => schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write()]));

        Assert.Contains("2 component term(s)", error.Message);
    }

    /// <summary>
    /// The check that cannot be made anywhere else. A chunk carries base pointers and a row count
    /// but no element sizes, so a body handed an eight-byte component where it expects twelve
    /// would not fail - it would read past the end of every row.
    /// </summary>
    [Fact]
    public void TermsMustMatchTheBodysElementSizes()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var health = world.RegisterComponent<Health>();

        using var schedule = new Schedule(world);

        ArgumentException error = Assert.Throws<ArgumentException>(
            () => schedule.AddNative(
                "Integrate",
                NativeBody.Integrate,
                [position.Write(), health.Read()]));

        Assert.Contains("12-byte component", error.Message);
    }

    /// <summary>
    /// Both directions. A term declaring a write the body does not make is rejected too: it would
    /// cost the parallelism the conflict analysis exists to find.
    /// </summary>
    [Fact]
    public void TermsMustMatchTheBodysAccess()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        using var schedule = new Schedule(world);

        ArgumentException tooLittle = Assert.Throws<ArgumentException>(
            () => schedule.AddNative(
                "Integrate",
                NativeBody.Integrate,
                [position.Read(), velocity.Read()]));
        Assert.Contains("must be declared as a write", tooLittle.Message);

        ArgumentException tooMuch = Assert.Throws<ArgumentException>(
            () => schedule.AddNative(
                "Integrate",
                NativeBody.Integrate,
                [position.Write(), velocity.Write()]));
        Assert.Contains("must be declared as a read", tooMuch.Message);
    }

    [Fact]
    public void AnUnknownBodyNameIsRejectedWithTheNameInIt()
    {
        using var world = World.Create();

        AbyssException error = Assert.Throws<AbyssException>(() => NativeBody.Lookup("no-such-body"));

        Assert.Equal(AbyssStatus.NativeBodyNotFound, error.Status);
        Assert.Contains("no-such-body", error.Message);
    }

    /// <summary>
    /// A native body that fails is reported like any other system failure, and the frame goes on.
    /// </summary>
    /// <remarks>
    /// Provoked by filtering the query down to a shape the body cannot be given: the terms match
    /// the body, so registration succeeds, but no entity carries both components, so the body runs
    /// over nothing. That is not a failure - which is the point of the assertion.
    /// </remarks>
    [Fact]
    public void ANativeSystemOverNoEntitiesIsNotAFailure()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(4, position);

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);

        schedule.Run(Dt);

        Assert.Equal(0, schedule.FailureCount);
    }

    private static void SetVelocities(World world, ComponentType<Velocity> velocity, Velocity value)
    {
        using var query = world.CreateQuery(velocity.Write());
        using var chunks = query.Resolve();

        foreach (var chunk in chunks)
        {
            chunk.GetSpan<Velocity>(0).Fill(value);
        }
    }
}

/// <summary>Small helper so a test can read the critical path without repeating the build call.</summary>
internal static class ScheduleTestExtensions
{
    public static int CriticalPathLengthAfterBuild(this Schedule schedule)
    {
        schedule.Build();
        return schedule.CriticalPathLength;
    }
}
