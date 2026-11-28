using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures what the conflict analysis is actually for: running independent systems at the same
/// time.
/// </summary>
/// <remarks>
/// <para>
/// Four systems over the same 500,000 entities. Three write a component nothing else touches;
/// the fourth, <c>Drift</c>, writes <c>Velocity</c> - which <c>Integrate</c> reads. That pair
/// conflicts, so the schedule's critical path is two rather than one.
/// </para>
/// <para>
/// The dependency was not put there on purpose. It is the conflict analysis noticing a real
/// read-after-write relationship in a workload that looked independent at a glance, which is a
/// better argument for having the analysis than a synthetic best case would be.
/// </para>
/// <para>
/// The consequence is that speedup here is bounded by the longest dependency chain, not by the
/// core count, so the benchmark measures each system alone and prints both floors. Even without
/// the dependency the ceiling would be well under the core count: these systems stream several
/// megabytes per frame and do almost no arithmetic per byte, so they saturate memory bandwidth
/// long before they saturate cores. That is characteristic of ECS workloads, and better seen here
/// than discovered after building a scheduler that assumed parallelism was free.
/// </para>
/// </remarks>
internal static class ScheduleBenchmark
{
    private const int EntityCount = 500_000;
    private const int WarmupFrames = 20;
    private const int MeasuredFrames = 100;
    private const float DeltaTime = 1f / 60f;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== schedule: four systems, one dependency ===");
        Console.WriteLine($"{EntityCount:N0} entities, {Environment.ProcessorCount} logical cores");

        using var world = World.Create();

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        var decay = world.RegisterComponent<Decay>();

        world.Spawn(EntityCount, position, velocity, health, decay);
        SeedVelocities(world, velocity);

        using var schedule = new Schedule(world);
        schedule.Add("Integrate", [position.Write(), velocity.Read()], Integrate);
        schedule.Add("Regen", [health.Write()], Regen);
        schedule.Add("Decay", [decay.Write()], DecaySystem);
        schedule.Add("Drift", [velocity.Write()], Drift);
        schedule.Build();

        Console.WriteLine($"systems: {schedule.Count}, critical path: {schedule.CriticalPathLength}");
        Console.WriteLine("  (Integrate reads Velocity, which Drift writes -- so they cannot overlap)");

        double sequential = Measure(schedule, parallel: false);
        double parallel = Measure(schedule, parallel: true);

        // Each system measured alone, so the result below can be read against what the workload
        // actually permits rather than against the core count.
        double integrate = MeasureAlone(world, "Integrate", [position.Write(), velocity.Read()], Integrate);
        double regen = MeasureAlone(world, "Regen", [health.Write()], Regen);
        double decayCost = MeasureAlone(world, "Decay", [decay.Write()], DecaySystem);
        double drift = MeasureAlone(world, "Drift", [velocity.Write()], Drift);

        // The only edge in this workload is Integrate -> Drift, so the best a perfect scheduler
        // could do is that chain running alongside the two independent systems.
        double parallelFloor = Math.Max(integrate + drift, Math.Max(regen, decayCost));

        Console.WriteLine();
        Console.WriteLine("per-system cost, measured alone");
        Console.WriteLine($"  Integrate    {integrate,8:F4} ms");
        Console.WriteLine($"  Regen        {regen,8:F4} ms");
        Console.WriteLine($"  Decay        {decayCost,8:F4} ms");
        Console.WriteLine($"  Drift        {drift,8:F4} ms");

        Console.WriteLine();
        Console.WriteLine($"  sequential   {sequential,8:F4} ms/frame");
        Console.WriteLine($"  parallel     {parallel,8:F4} ms/frame");
        Console.WriteLine($"  speedup      {sequential / parallel,8:F2}x on {Environment.ProcessorCount} cores");
        Console.WriteLine();
        Console.WriteLine($"  critical-path floor {parallelFloor,8:F4} ms  (Integrate -> Drift, plus the rest alongside)");
        Console.WriteLine($"  achieved            {parallelFloor / parallel * 100,8:F1}% of that floor");
    }

    /// <summary>Times one system running by itself, to establish what the workload permits.</summary>
    private static double MeasureAlone(
        World world,
        string name,
        ReadOnlySpan<QueryTerm> terms,
        SystemBody body)
    {
        using var schedule = new Schedule(world);
        schedule.Add(name, terms, body);
        return Measure(schedule, parallel: false);
    }

    private static double Measure(Schedule schedule, bool parallel)
    {
        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            Step(schedule, parallel);
        }

        var timer = new Stopwatch();
        double total = 0;

        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            timer.Restart();
            Step(schedule, parallel);
            timer.Stop();
            total += timer.Elapsed.TotalMilliseconds;
        }

        return total / MeasuredFrames;
    }

    private static void Step(Schedule schedule, bool parallel)
    {
        if (parallel)
        {
            schedule.RunParallel(DeltaTime);
        }
        else
        {
            schedule.Run(DeltaTime);
        }
    }

    private static void SeedVelocities(World world, ComponentType<Velocity> velocity)
    {
        using var seed = world.CreateQuery(velocity.Write());
        using var chunks = seed.Resolve();

        foreach (var chunk in chunks)
        {
            chunk.GetSpan<Velocity>(0).Fill(new Velocity { X = 1f, Y = 2f, Z = 3f });
        }
    }

    // Each body keeps its per-entity loop in a separate method rather than inline: the schedule
    // wraps a system run in try/finally to scope its borrow, and the JIT optimizes less inside an
    // exception-handling region. The delegate boundary already provides that split here, but the
    // inner methods make it explicit and survive inlining decisions.

    private static void Integrate(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            IntegrateChunk(chunk, context.DeltaTime);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void IntegrateChunk(Chunk chunk, float dt)
    {
        Span<Position> positions = chunk.GetSpan<Position>(0);
        ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(1);

        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * dt;
            positions[i].Y += velocities[i].Y * dt;
            positions[i].Z += velocities[i].Z * dt;
        }
    }

    private static void Regen(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            RegenChunk(chunk);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegenChunk(Chunk chunk)
    {
        Span<Health> healths = chunk.GetSpan<Health>(0);
        for (int i = 0; i < healths.Length; i++)
        {
            healths[i].Current = Math.Min(healths[i].Current + 1, 100);
        }
    }

    private static void DecaySystem(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            DecayChunk(chunk, context.DeltaTime);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DecayChunk(Chunk chunk, float dt)
    {
        Span<Decay> decays = chunk.GetSpan<Decay>(0);
        for (int i = 0; i < decays.Length; i++)
        {
            decays[i].Remaining = MathF.Max(decays[i].Remaining - dt, 0f);
        }
    }

    private static void Drift(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            DriftChunk(chunk, context.DeltaTime);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DriftChunk(Chunk chunk, float dt)
    {
        Span<Velocity> velocities = chunk.GetSpan<Velocity>(0);
        for (int i = 0; i < velocities.Length; i++)
        {
            velocities[i].Y -= 9.81f * dt * 0.001f;
        }
    }
}

/// <summary>Health component for the schedule benchmark.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Health
{
    public int Current;
    public int Max;
}

/// <summary>A countdown component, so one more system has something of its own to write.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Decay
{
    public float Remaining;
}
