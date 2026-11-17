using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// What a frame of a hundred thousand entities moved by one C# system costs, part by part: the
/// system's own loop, the schedule around it, the world's tick and Bevy's frame.
/// </summary>
/// <remarks>
/// Two kinds of work, each the shape of something real: the window demo's cubes, turned by a
/// quaternion built for each, and the Orbit sample's swarm, sent round a circle by a sine and a
/// cosine each, each on one thread and then a slice a core through
/// <see cref="SystemContext.ForEachChunkParallel"/>. Run alone with <c>swarm</c>.
/// </remarks>
internal static class SwarmBenchmark
{
    private const int Count = 100_000;
    private const int WarmupFrames = 30;
    private const int MeasuredFrames = 100;
    private const float DeltaTime = 1f / 60f;

    /// <summary>The time the system's own loop took, summed over the frames measured.</summary>
    private static long _loopTicks;

    public static void Run()
    {
        Console.WriteLine($"=== a swarm: {Count:N0} entities written by one C# system ===");
        Console.WriteLine();
        Measure("turning, a quaternion each", Turn, parallel: false);
        Measure("turning, a slice a core", Turn, parallel: true);
        Measure("circling, a sine and a cosine each", Circle, parallel: false);
        Measure("circling, a slice a core", Circle, parallel: true);
    }

    /// <summary>The window demo's spin: a quaternion from an axis and an angle, for each.</summary>
    private static void Turn(Span<Transform> transforms, Span<Circling> swirls)
    {
        for (int i = 0; i < transforms.Length; i++)
        {
            ref Circling round = ref swirls[i];
            round.Angle += DeltaTime * round.Speed;
            Quaternion rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(new Vector3(0.3f, 1f, 0.2f)), round.Angle);
            transforms[i].Rotation = Vector128.Create(rotation.X, rotation.Y, rotation.Z, rotation.W);
        }
    }

    /// <summary>The Orbit sample's swirl: round a circle, a sine and a cosine for each.</summary>
    private static void Circle(Span<Transform> transforms, Span<Circling> swirls)
    {
        for (int i = 0; i < transforms.Length; i++)
        {
            ref Circling round = ref swirls[i];
            round.Angle = (round.Angle + (round.Speed * DeltaTime)) % MathF.Tau;
            transforms[i].TranslationX = round.Radius * MathF.Cos(round.Angle);
            transforms[i].TranslationZ = round.Radius * MathF.Sin(round.Angle);
        }
    }

    private delegate void Body(Span<Transform> transforms, Span<Circling> swirls);

    private static void Measure(string what, Body body, bool parallel)
    {
        using var world = World.Create();
        ComponentType<Transform> transform = world.Transform();
        ComponentType<Circling> swirl = world.RegisterComponent<Circling>();
        Spawn(world, transform, swirl);

        // Made once, so the frames measured allocate no delegate for it.
        ParallelChunkBody sliced = (Chunk chunk, in SystemContext slice) =>
            body(chunk.GetSpan<Transform>(0), chunk.GetSpan<Circling>(1));

        using var schedule = new Schedule(world);
        schedule.Add("Swarm", [transform.Write(), swirl.Write()], context =>
        {
            long started = Stopwatch.GetTimestamp();
            if (parallel)
            {
                context.ForEachChunkParallel(sliced);
            }
            else
            {
                foreach (Chunk chunk in context.Chunks)
                {
                    body(chunk.GetSpan<Transform>(0), chunk.GetSpan<Circling>(1));
                }
            }

            _loopTicks += Stopwatch.GetTimestamp() - started;
        });

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            schedule.Run(DeltaTime);
            world.Tick();
            world.RunBevyFrame();
        }

        _loopTicks = 0;
        long run = 0, tick = 0, bevy = 0;

        // Every thread's, the pool's with them; nothing else runs in the bench.
        long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            long a = Stopwatch.GetTimestamp();
            schedule.Run(DeltaTime);
            long b = Stopwatch.GetTimestamp();
            world.Tick();
            long c = Stopwatch.GetTimestamp();
            world.RunBevyFrame();
            long d = Stopwatch.GetTimestamp();
            (run, tick, bevy) = (run + (b - a), tick + (c - b), bevy + (d - c));
        }

        long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;

        double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency / MeasuredFrames;
        double loop = Ms(_loopTicks);
        Console.WriteLine($"  {what}:");
        Console.WriteLine($"    the system's loop      {loop,8:F3} ms   {loop * 1e6 / Count,6:F1} ns an entity");
        Console.WriteLine($"    the schedule around it {Ms(run) - loop,8:F3} ms");
        Console.WriteLine($"    the world's tick       {Ms(tick),8:F3} ms");
        Console.WriteLine($"    Bevy's frame           {Ms(bevy),8:F3} ms");
        Console.WriteLine($"    allocated a frame      {allocated / MeasuredFrames,8:N0} bytes");
        Console.WriteLine();
    }

    /// <summary>The swarm: each with a transform, a global transform and a place on its circle.</summary>
    private static void Spawn(World world, ComponentType<Transform> transform, ComponentType<Circling> swirl)
    {
        Archetype swarm = world.CreateArchetype(transform.Id, world.GlobalTransform().Id, swirl.Id);
        CommandBuffer commands = world.CreateCommandBuffer();
        SpawnBatch spawned = commands.Spawn(swarm, Count);
        spawned.GetSpan<Transform>(0).Fill(Transform.Identity);
        Span<Circling> swirls = spawned.GetSpan<Circling>(2);
        var random = new Random(7);
        for (int i = 0; i < swirls.Length; i++)
        {
            swirls[i] = new Circling(4f + (random.NextSingle() * 8f), 0.2f + (random.NextSingle() * 0.4f), random.NextSingle() * MathF.Tau);
        }

        world.Apply(commands);
    }
}

/// <summary>Where one of the swarm is on its circle, as the Orbit sample's swarm keeps it.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Circling(float radius, float speed, float angle)
{
    public float Radius = radius;
    public float Speed = speed;
    public float Angle = angle;
}
