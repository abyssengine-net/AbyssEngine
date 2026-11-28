using System.Diagnostics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures what development-time borrow checking costs, now that it covers resources too.
/// </summary>
/// <remarks>
/// <para>
/// The ledger is documented as cheap enough to leave on during development - a counter per
/// component or resource a system touches, updated once per run rather than per entity. That was
/// asserted and never measured, and it stopped being self-evident when resource borrows were
/// added: a system now crosses the boundary twice more per run to give its borrows back.
/// </para>
/// <para>
/// So two configurations. The first isolates the per-run overhead behind empty bodies, which is
/// the number that says whether the design is sound. The second puts it in a frame doing real
/// work, which is the number that says whether a developer would notice. Reporting only the
/// second would hide the cost in the noise of a millisecond-scale workload; reporting only the
/// first would make a few microseconds sound like a problem.
/// </para>
/// </remarks>
internal static class BorrowCheckBenchmark
{
    private const int MeasuredFrames = 200;
    private const int WarmupFrames = 50;
    private const float DeltaTime = 1f / 60f;

    /// <summary>Systems in the isolation run - enough that per-run cost dominates the frame.</summary>
    private const int SystemCount = 32;

    /// <summary>Entities in the isolation run. Small, so the bodies cannot hide the overhead.</summary>
    private const int SmallWorld = 1_000;

    /// <summary>
    /// How many tables the isolation run's entities are spread over.
    /// </summary>
    /// <remarks>
    /// The axis that matters since borrows became per column: a query resolving to 64 chunks takes
    /// 64 times the borrows of one resolving to a single chunk. One table would measure the best
    /// case and call it the answer.
    /// </remarks>
    private static readonly int[] TableSpreads = [1, 8, 64, 512];

    private const int EntityCount = 500_000;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== borrow ledger: what development-time checking costs ===");
        Console.WriteLine();
        Console.WriteLine($"  in isolation: {SystemCount} systems, empty bodies, {SmallWorld:N0} entities");
        Console.WriteLine("  tables         off          on        delta    per system run");

        foreach (int tables in TableSpreads)
        {
            (double off, double on) = MeasureIsolated(tables);
            double deltaUs = (on - off) * 1000.0;

            Console.WriteLine(
                $"  {tables,6}  {off,8:F4} ms  {on,8:F4} ms  {deltaUs,8:F2} us  " +
                $"{deltaUs * 1000 / SystemCount,10:F1} ns");
        }

        // Borrows are keyed by (table, component), so acquiring costs one counter update per
        // column a query resolved to rather than one per component. That is the same order as
        // resolution itself, which already visits every one of those columns to find its base
        // pointer - so the ledger stays a constant factor on top of resolving rather than
        // changing its shape. The column above is what that actually costs.
        Console.WriteLine();
        Console.WriteLine($"  in a real frame: {EntityCount:N0} entities, four systems");
        Console.WriteLine("                      off          on        delta");

        foreach (bool parallel in (bool[])[false, true])
        {
            (double off, double on) = MeasureRealistic(parallel);
            Console.WriteLine(
                $"  {(parallel ? "parallel" : "sequential"),-10} {off,8:F4} ms  {on,8:F4} ms  " +
                $"{(on - off) / off * 100,7:F2}%");
        }

        // Four systems at the rate above is well under a microsecond against a frame of several
        // hundred, so the real-frame deltas land inside run-to-run variance and come out either
        // side of zero. That is the finding - not that checking is free, but that the isolated
        // figure is the only one of the two worth quoting.
        Console.WriteLine();
        Console.WriteLine("  the real-frame delta sits below this workload's noise floor; the");
        Console.WriteLine("  isolated per-run figure is the one to trust.");
    }

    /// <summary>
    /// Times both modes in a way neither can win by going second.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The first version of this reported that turning borrow checking <i>on</i> made a frame 30%
    /// faster, which is not a thing a counter can do. The "off" pass simply ran first and paid for
    /// tiering the bodies, and the "on" pass inherited the warm code. Attributing warmup to
    /// whichever mode happened to go first is a mistake this repository has made before.
    /// </para>
    /// <para>
    /// So both modes are warmed before either is timed, each is then timed twice in alternating
    /// order, and the minimum is taken - a mode cannot inherit the other's warmth, and a single
    /// scheduling hiccup cannot become the headline.
    /// </para>
    /// </remarks>
    private static (double Off, double On) MeasurePair(World world, Schedule schedule, bool parallel)
    {
        Warm(world, schedule, parallel, checking: false);
        Warm(world, schedule, parallel, checking: true);

        double off = Measure(world, schedule, parallel, checking: false);
        double on = Measure(world, schedule, parallel, checking: true);
        on = Math.Min(on, Measure(world, schedule, parallel, checking: true));
        off = Math.Min(off, Measure(world, schedule, parallel, checking: false));

        return (off, on);
    }

    /// <summary>
    /// Many systems over almost no entities, so the frame is nearly all per-run overhead.
    /// </summary>
    /// <remarks>
    /// Every system reads, so none of them conflict and the ledger never has to reject anything -
    /// measuring the cost of the check succeeding, which is the case a development build pays on
    /// every frame. Each system also declares a resource, because the resource borrow is the half
    /// that was added last and the half that costs an extra boundary crossing per run.
    /// </remarks>
    private static (double Off, double On) MeasureIsolated(int tables)
    {
        using var world = World.Create();

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var gravity = world.RegisterResource<Gravity>();

        // One marker component per table, so the same entities land in `tables` distinct shapes
        // and every query below resolves to that many chunks.
        int each = Math.Max(SmallWorld / tables, 1);
        for (int i = 0; i < tables; i++)
        {
            var marker = world.RegisterComponent<ArchetypeBenchmark.Marker>($"Spread{i}");
            world.Spawn(each, position.Id, velocity.Id, marker.Id);
        }

        world.InsertResource(gravity);

        using var schedule = new Schedule(world);
        for (int i = 0; i < SystemCount; i++)
        {
            schedule.Add(
                $"Reader{i}",
                [position.Read(), velocity.Read()],
                default,
                [gravity.Read()],
                static _ => { });
        }

        schedule.Build();

        return MeasurePair(world, schedule, parallel: false);
    }

    /// <summary>The same question against a frame whose cost is dominated by real work.</summary>
    private static (double Off, double On) MeasureRealistic(bool parallel)
    {
        using var world = World.Create();

        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        var gravity = world.RegisterResource<Gravity>();

        world.Spawn(EntityCount, position, velocity, health);
        world.InsertResource(gravity);

        using var schedule = new Schedule(world);
        schedule.Add("Integrate", [position.Write(), velocity.Read()], Integrate);
        schedule.Add("Regen", [health.Write()], Regen);
        schedule.Add("Fall", [velocity.Write()], default, [gravity.Read()], Fall);
        schedule.Add("Tick", [], default, [gravity.Write()], static _ => { });
        schedule.Build();

        return MeasurePair(world, schedule, parallel);
    }

    private static void Warm(World world, Schedule schedule, bool parallel, bool checking)
    {
        world.BorrowChecking = checking;

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            RunFrame(schedule, parallel);
        }

        world.BorrowChecking = false;
    }

    private static double Measure(World world, Schedule schedule, bool parallel, bool checking)
    {
        world.BorrowChecking = checking;

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            RunFrame(schedule, parallel);
        }

        var timer = Stopwatch.StartNew();
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            RunFrame(schedule, parallel);
        }

        timer.Stop();
        world.BorrowChecking = false;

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

    private static void Integrate(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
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
    }

    private static void Regen(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            Span<Health> health = chunk.GetSpan<Health>(0);
            for (int i = 0; i < health.Length; i++)
            {
                health[i].Current = Math.Min(health[i].Current + 1, 100);
            }
        }
    }

    private static void Fall(SystemContext context)
    {
        float pull = context.Resource<Gravity>(0).Value.Strength * context.DeltaTime;

        foreach (var chunk in context.Chunks)
        {
            Span<Velocity> velocities = chunk.GetSpan<Velocity>(0);
            for (int i = 0; i < velocities.Length; i++)
            {
                velocities[i].Y -= pull;
            }
        }
    }
}

/// <summary>A resource, so the benchmark exercises the ledger's second space.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct Gravity
{
    public float Strength;
}
