using System.Diagnostics;
using System.Runtime.CompilerServices;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures the scheduler at the system counts a real game reaches.
/// </summary>
/// <remarks>
/// <para>
/// Every other scheduling measurement in this repository uses four systems, which says nothing
/// about a game with eighty. Three things could go wrong as that number grows and none is visible
/// at four.
/// </para>
/// <para>
/// <b>The native lock.</b> <c>RunSystem</c> enters it twice per run - once to resolve the query and
/// fetch resources, once to mark and release - and that section is serial however many cores are
/// available. As systems get smaller and more numerous, a fixed serial cost per system eventually
/// exceeds the parallel work it guards.
/// </para>
/// <para>
/// <b>Planning.</b> Conflict analysis is pairwise, so it is O(n^2) in systems, and the schedule then
/// resolves each conflicting id to an index by linear scan. Once per schedule change rather than
/// once per frame, but "once" still has to be fast enough to hot-reload.
/// </para>
/// <para>
/// <b>Arithmetic intensity.</b> This one is not a flaw in the engine and is the reason the sweep is
/// run twice. A first version used eight multiply-adds per twelve-byte element, called that
/// compute-bound, and measured a 5.6x ceiling that looked like an executor limit. It was memory
/// bandwidth: at sixty-four rounds the same schedule reaches 14.4x. Reporting only the first would
/// have blamed the scheduler for the memory system, so both are reported and the gap between them
/// is the point.
/// </para>
/// <para>
/// Systems here are fully independent - each owns its own component and its own entities, so the
/// critical path is one and nothing in the result is the workload's dependency structure.
/// </para>
/// </remarks>
internal static class ScheduleScalingBenchmark
{
    private const int WarmupFrames = 20;
    private const int MeasuredFrames = 60;
    private const float DeltaTime = 1f / 60f;

    /// <summary>System counts to sweep. 128 is past what most games have, deliberately.</summary>
    private static readonly int[] SystemCounts = [4, 16, 64, 128];

    /// <summary>Rows per system when the bodies are substantial.</summary>
    private const int FatRows = 10_000;

    /// <summary>
    /// Rows per system when the bodies are tiny - the case that exposes per-run overhead.
    /// </summary>
    /// <remarks>
    /// A game's schedule is mostly small systems, not a handful of enormous ones. If splitting work
    /// into more systems makes a frame slower, this is where it shows.
    /// </remarks>
    private const int ThinRows = 200;

    /// <summary>How much arithmetic a body does per element.</summary>
    /// <remarks>
    /// A type parameter rather than a field so the round count is a compile-time constant in each
    /// instantiation - a mutable static would leave the inner loop bound unfoldable and change the
    /// generated code, which is the thing being compared. Each instantiation also warms up
    /// independently, which keeps one intensity from tiering the other's loop.
    /// </remarks>
    private interface IIntensity
    {
        static abstract int Rounds { get; }

        static abstract string Label { get; }
    }

    /// <summary>The shape a real ECS system has: little arithmetic per byte touched.</summary>
    private struct Streaming : IIntensity
    {
        public static int Rounds => 8;

        public static string Label => "streaming (8 ops/element)";
    }

    /// <summary>Enough arithmetic to leave the memory system out of the answer.</summary>
    private struct ComputeHeavy : IIntensity
    {
        public static int Rounds => 64;

        public static string Label => "compute-heavy (64 ops/element)";
    }

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== schedule scaling: dozens of systems, not four ===");
        Console.WriteLine(
            $"{Environment.ProcessorCount} logical cores, independent systems, critical path 1");
        Console.WriteLine("  (read speedup against PHYSICAL cores; hybrid CPUs have slow cores too)");

        Report<Streaming>(FatRows);
        Report<ComputeHeavy>(FatRows);
        Report<Streaming>(ThinRows);

        Console.WriteLine();
        Console.WriteLine("  planning, once per schedule change:");
        Console.WriteLine("  systems   independent   all-conflicting");

        foreach (int count in SystemCounts)
        {
            double independent = MeasureBuild(count, conflicting: false);
            double conflicting = MeasureBuild(count, conflicting: true);
            Console.WriteLine($"  {count,7}    {independent,7:F3} ms    {conflicting,9:F3} ms");
        }
    }

    private static void Report<TIntensity>(int rows)
        where TIntensity : struct, IIntensity
    {
        Console.WriteLine();
        Console.WriteLine($"  {rows:N0} entities per system, {TIntensity.Label}");
        Console.WriteLine("  systems   sequential     parallel   speedup   per system");

        foreach (int count in SystemCounts)
        {
            (double sequential, double parallel) = Measure<TIntensity>(count, rows);

            Console.WriteLine(
                $"  {count,7}   {sequential,8:F4} ms  {parallel,8:F4} ms   " +
                $"{sequential / parallel,6:F2}x  {parallel * 1000 / count,8:F2} us");
        }
    }

    private static (double Sequential, double Parallel) Measure<TIntensity>(int systemCount, int rows)
        where TIntensity : struct, IIntensity
    {
        using var world = World.Create();
        using var schedule = Build<TIntensity>(world, systemCount, rows, conflicting: false);

        // Both modes warmed before either is timed, then each timed twice in alternating order and
        // reduced with min. The first timed pass in a process otherwise pays for tiering the
        // bodies and hands the second mode a free win - a mistake made here once already.
        Warm(schedule, parallel: false);
        Warm(schedule, parallel: true);

        double sequential = Measure(schedule, parallel: false);
        double parallel = Measure(schedule, parallel: true);
        parallel = Math.Min(parallel, Measure(schedule, parallel: true));
        sequential = Math.Min(sequential, Measure(schedule, parallel: false));

        return (sequential, parallel);
    }

    /// <summary>
    /// Times <see cref="Schedule.Build"/>, which is where the pairwise conflict analysis happens.
    /// </summary>
    /// <remarks>
    /// The all-conflicting case is the worst one on purpose: every system writes the same component,
    /// so the analysis produces every pair and the schedule then resolves each of them to an index
    /// by linear scan.
    /// </remarks>
    private static double MeasureBuild(int systemCount, bool conflicting)
    {
        using var world = World.Create();
        using var schedule = Build<Streaming>(world, systemCount, ThinRows, conflicting);

        for (int i = 0; i < 5; i++)
        {
            schedule.Build();
        }

        const int Builds = 20;
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < Builds; i++)
        {
            schedule.Build();
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / Builds;
    }

    /// <summary>
    /// Builds a world and schedule of <paramref name="systemCount"/> systems.
    /// </summary>
    /// <remarks>
    /// Independent systems each get their own component and their own entities, so each resolves to
    /// exactly one table and no two can conflict. The conflicting variant points every system at
    /// one shared component instead, which is the worst case for planning.
    /// </remarks>
    private static Schedule Build<TIntensity>(
        World world,
        int systemCount,
        int rows,
        bool conflicting)
        where TIntensity : struct, IIntensity
    {
        var schedule = new Schedule(world);

        if (conflicting)
        {
            var shared = world.RegisterComponent<Position>("Shared");
            world.Spawn(rows, shared.Id);

            for (int i = 0; i < systemCount; i++)
            {
                schedule.Add($"System{i}", [shared.Write()], Work<TIntensity>);
            }
        }
        else
        {
            for (int i = 0; i < systemCount; i++)
            {
                // Registration makes a distinct component per name regardless of the CLR type, so
                // one struct yields as many independent components as there are systems.
                var own = world.RegisterComponent<Position>($"Owned{i}");
                world.Spawn(rows, own.Id);
                schedule.Add($"System{i}", [own.Write()], Work<TIntensity>);
            }
        }

        schedule.Build();
        return schedule;
    }

    private static void Warm(Schedule schedule, bool parallel)
    {
        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            RunFrame(schedule, parallel);
        }
    }

    private static double Measure(Schedule schedule, bool parallel)
    {
        var timer = Stopwatch.StartNew();
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            RunFrame(schedule, parallel);
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / MeasuredFrames;
    }

    private static void RunFrame(Schedule schedule, bool parallel)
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

    private static void Work<TIntensity>(SystemContext context)
        where TIntensity : struct, IIntensity
    {
        foreach (var chunk in context.Chunks)
        {
            WorkChunk<TIntensity>(chunk);
        }
    }

    /// <summary>
    /// The per-chunk loop, in its own method so it sits outside the try/finally that scopes the
    /// borrow - the same constraint every other benchmark here observes.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WorkChunk<TIntensity>(Chunk chunk)
        where TIntensity : struct, IIntensity
    {
        Span<Position> values = chunk.GetSpan<Position>(0);

        for (int i = 0; i < values.Length; i++)
        {
            // A dependent chain per element, so the arithmetic cannot be folded away and the time
            // really is work this core had to do. Elements stay independent of each other, which
            // is what lets out-of-order execution keep several in flight.
            float x = values[i].X;
            for (int round = 0; round < TIntensity.Rounds; round++)
            {
                x = (x * 1.000001f) + 0.5f;
            }

            values[i].X = x;
        }
    }
}
