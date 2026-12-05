using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// The Phase 1 proof of concept: 500,000 entities integrated from C#, straight over Bevy's own
/// memory.
/// </summary>
/// <remarks>
/// Two things have to be true for the architecture to be worth building on, and this program
/// checks both:
/// <list type="number">
/// <item>
/// <description>
/// <b>Speed.</b> Per-frame cost should sit close to the native Rust baselines printed by
/// <c>cargo run --release -p abyss-bench</c>. If C# were paying an FFI call per entity, the gap
/// would be orders of magnitude, not percent.
/// </description>
/// </item>
/// <item>
/// <description>
/// <b>No garbage.</b> The measured loop must allocate nothing and trigger no collection. A
/// gameplay loop that allocates cannot deliver a GC-pause-free runtime no matter how fast it is,
/// so the allocation counters are reported as a pass/fail result rather than as trivia.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal static class Program
{
    private const int EntityCount = 500_000;
    private const int WarmupFrames = 20;
    private const int MeasuredFrames = 200;
    private const float DeltaTime = 1f / 60f;

    private static int Main(string[] args)
    {
        // One benchmark alone, by its name: `scenes`, `swarm` or `calls`.
        if (args is ["calls"])
        {
            CallCostBenchmark.Run();
            return 0;
        }

        if (args is ["scenes"])
        {
            SceneLoadBenchmark.Run();
            return 0;
        }

        if (args is ["swarm"])
        {
            SwarmBenchmark.Run();
            return 0;
        }

        Console.WriteLine("AbyssEngine Phase 1 -- C# over shared Bevy memory");
        Console.WriteLine($"{EntityCount:N0} entities, {WarmupFrames} warmup + {MeasuredFrames} measured frames");
        Console.WriteLine($"runtime: {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.OSArchitecture}");
        Console.WriteLine($"server GC: {System.Runtime.GCSettings.IsServerGC}, tiered PGO active: {!Debugger.IsAttached}");
        Console.WriteLine();

#if DEBUG
        Console.WriteLine("WARNING: debug build. Run with -c Release or these numbers mean nothing.");
        Console.WriteLine();
#endif

        using var world = World.Create();

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();

        var spawnTimer = Stopwatch.StartNew();
        world.Spawn(EntityCount, position, velocity);
        spawnTimer.Stop();
        Console.WriteLine($"spawned {world.EntityCount:N0} entities in {spawnTimer.Elapsed.TotalMilliseconds:F1} ms");

        using var query = world.CreateQuery(position.Write(), velocity.Read());

        SeedVelocities(world, velocity);

        // Warmup lets the JIT tier up the integration loop before anything is recorded.
        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            Integrate(query);
        }

        // Everything the measurement loop itself needs is allocated before the baseline is
        // captured, so the counters below describe the engine rather than the harness.
        var frameTimes = new double[MeasuredFrames];
        var timer = new Stopwatch();

        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        int gen0Before = GC.CollectionCount(0);
        int gen1Before = GC.CollectionCount(1);
        int gen2Before = GC.CollectionCount(2);

        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            timer.Restart();
            Integrate(query);
            timer.Stop();
            frameTimes[frame] = timer.Elapsed.TotalMilliseconds;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        int gen0 = GC.CollectionCount(0) - gen0Before;
        int gen1 = GC.CollectionCount(1) - gen1Before;
        int gen2 = GC.CollectionCount(2) - gen2Before;

        bool correct = Verify(query);
        Report(frameTimes, allocated, gen0, gen1, gen2);

        bool allocationFree = allocated == 0 && gen0 == 0 && gen1 == 0 && gen2 == 0;

        Console.WriteLine();
        Console.WriteLine($"result: {(correct ? "PASS" : "FAIL")} correctness, " +
                          $"{(allocationFree ? "PASS" : "FAIL")} allocation-free");

        ScheduleBenchmark.Run();

        GeneratedSystemBenchmark.Run();

        SpawnBenchmark.Run();

        RetagBenchmark.Run();

        NativeSystemBenchmark.Run();

        TransformBenchmark.Run();

        ArchetypeBenchmark.Run();

        BorrowCheckBenchmark.Run();

        ScheduleScalingBenchmark.Run();

        SceneLoadBenchmark.Run();

        return correct && allocationFree ? 0 : 1;
    }

    /// <summary>
    /// The system under test: one boundary crossing, then a native loop over every entity.
    /// </summary>
    /// <remarks>
    /// The resolve happens every frame rather than being hoisted out of the loop, because a real
    /// game changes the world's shape between frames and cached chunks would be unsound. Paying
    /// it here keeps the measurement honest.
    /// </remarks>
    private static void Integrate(Query query)
    {
        // `using` is the documented way to bound a borrow, so the benchmark uses it: if the safe
        // pattern cost anything measurable, people would stop using it. With borrow checking off
        // the release is a cached-field check in managed code and never reaches the boundary.
        using var chunks = query.Resolve();

        foreach (var chunk in chunks)
        {
            IntegrateChunk(chunk);
        }
    }

    /// <summary>
    /// The per-chunk loop, deliberately in its own method rather than inline above.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <c>using</c> compiles to try/finally, and the JIT optimizes less aggressively inside an
    /// exception-handling region - measured at roughly 7% on this loop when the body sat directly
    /// inside the <c>using</c> scope. Keeping the hot loop in a separate, non-inlined method puts
    /// it outside the EH region, so borrow scoping costs one call per chunk per frame instead of
    /// a slower loop over every entity.
    /// </para>
    /// <para>
    /// This is a constraint on the Phase 2 source generators, not a quirk of this benchmark: code
    /// they emit must not place a per-entity loop inside the try/finally that scopes a borrow.
    /// </para>
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void IntegrateChunk(Chunk chunk)
    {
        Span<Position> positions = chunk.GetSpan<Position>(0);
        ReadOnlySpan<Velocity> velocities = chunk.GetReadOnlySpan<Velocity>(1);

        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * DeltaTime;
            positions[i].Y += velocities[i].Y * DeltaTime;
            positions[i].Z += velocities[i].Z * DeltaTime;
        }
    }

    /// <summary>
    /// Fills in velocities by writing through the chunk spans.
    /// </summary>
    /// <remarks>
    /// Entities spawn zeroed, so this is also what proves the integration loop is doing something:
    /// with zero velocities, every frame would be a no-op and the verification below would fail.
    /// </remarks>
    private static void SeedVelocities(World world, ComponentType<Velocity> velocity)
    {
        // A separate query, because the benchmark's own query declares Velocity read-only.
        // Registering the component again would not work: each registration creates a distinct
        // component id, so it would produce a second, unrelated Velocity that nothing carries.
        using var writable = world.CreateQuery(velocity.Write());

        foreach (var chunk in writable.Resolve())
        {
            Span<Velocity> velocities = chunk.GetSpan<Velocity>(0);
            for (int i = 0; i < velocities.Length; i++)
            {
                velocities[i] = new Velocity { X = 1f, Y = 2f, Z = 3f };
            }
        }
    }

    private static bool Verify(Query query)
    {
        const int TotalFrames = WarmupFrames + MeasuredFrames;
        float expectedX = 1f * DeltaTime * TotalFrames;
        float expectedY = 2f * DeltaTime * TotalFrames;
        float expectedZ = 3f * DeltaTime * TotalFrames;

        int checkedEntities = 0;
        foreach (var chunk in query.Resolve())
        {
            ReadOnlySpan<Position> positions = chunk.GetReadOnlySpan<Position>(0);
            foreach (var p in positions)
            {
                // Tolerance covers float accumulation over 220 additions, not a wrong answer.
                if (MathF.Abs(p.X - expectedX) > expectedX * 1e-3f ||
                    MathF.Abs(p.Y - expectedY) > expectedY * 1e-3f ||
                    MathF.Abs(p.Z - expectedZ) > expectedZ * 1e-3f)
                {
                    Console.WriteLine(
                        $"  verification failed at entity {checkedEntities}: " +
                        $"({p.X}, {p.Y}, {p.Z}) != ({expectedX}, {expectedY}, {expectedZ})");
                    return false;
                }

                checkedEntities++;
            }
        }

        Console.WriteLine($"verified {checkedEntities:N0} entities against the expected trajectory");
        return checkedEntities == EntityCount;
    }

    private static void Report(double[] frameTimes, long allocated, int gen0, int gen1, int gen2)
    {
        var sorted = (double[])frameTimes.Clone();
        Array.Sort(sorted);

        double mean = 0;
        foreach (double t in frameTimes)
        {
            mean += t;
        }

        mean /= frameTimes.Length;

        double median = sorted[sorted.Length / 2];
        double min = sorted[0];
        double p99 = sorted[(int)(sorted.Length * 0.99)];
        double throughput = EntityCount / (mean / 1000.0) / 1_000_000.0;
        double nsPerEntity = mean * 1_000_000.0 / EntityCount;

        Console.WriteLine();
        Console.WriteLine("frame time over the measured window");
        Console.WriteLine($"  mean     {mean,10:F4} ms");
        Console.WriteLine($"  median   {median,10:F4} ms");
        Console.WriteLine($"  min      {min,10:F4} ms");
        Console.WriteLine($"  p99      {p99,10:F4} ms");
        Console.WriteLine();
        Console.WriteLine($"  throughput    {throughput,8:F1} M entities/s");
        Console.WriteLine($"  per entity    {nsPerEntity,8:F3} ns");
        Console.WriteLine();
        Console.WriteLine("garbage collector");
        Console.WriteLine($"  allocated     {allocated,8:N0} bytes across {MeasuredFrames} frames");
        Console.WriteLine($"  collections   gen0={gen0} gen1={gen1} gen2={gen2}");
    }
}

/// <summary>Position component, declared in C# and registered with the native world.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Position
{
    public float X;
    public float Y;
    public float Z;
}

/// <summary>Velocity component, declared in C# and registered with the native world.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Velocity
{
    public float X;
    public float Y;
    public float Z;
}
