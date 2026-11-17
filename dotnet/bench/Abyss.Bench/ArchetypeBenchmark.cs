using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures what happens as a world acquires more archetypes.
/// </summary>
/// <remarks>
/// <para>
/// The engine's central claim is that boundary cost scales with archetype count rather than entity
/// count. Every other measurement in this repository uses one or two archetypes, which is the best
/// case for that claim and says nothing about where it stops holding.
/// </para>
/// <para>
/// A real game does not stay at two. Adding and removing components moves entities into archetypes
/// nobody planned, and parenting does the same; a few dozen component types combine into far more
/// shapes than anyone enumerates.
/// </para>
/// <para>
/// The answer turns out to be that the engine is fine and the <i>JIT</i> is the thing that
/// notices. Both the cold and warm columns are reported because the gap between them is the
/// finding — see <see cref="MeasureBoth{TTag}"/>.
/// </para>
/// </remarks>
internal static class ArchetypeBenchmark
{
    private const int EntityCount = 500_000;
    private const int MeasuredFrames = 50;
    private const float DeltaTime = 1f / 60f;

    /// <summary>Frames before the cold measurement — what a game's first moments look like.</summary>
    private const int ColdFrames = 10;

    /// <summary>Frames before the warm one, enough for tiered compilation to have finished.</summary>
    private const int WarmFrames = 600;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== archetype scaling ===");
        Console.WriteLine($"{EntityCount:N0} entities spread evenly across N archetypes");
        Console.WriteLine();
        Console.WriteLine("  archetypes   rows/table    resolve   cold ns/e   warm ns/e");

        // Each spread gets its own tag so the loop it runs is a distinct compiled method with its
        // own tiering state. Sharing one method would let the first spread measured warm up the
        // rest, which is exactly the effect being measured.
        Report<Tag0>(1);
        Report<Tag1>(8);
        Report<Tag2>(64);
        Report<Tag3>(512);

        Console.WriteLine();
        Console.WriteLine("  a query matching ONE archetype, as the world gains others:");
        Console.WriteLine("  archetypes    resolve   matched");

        foreach (int spread in Spreads)
        {
            (double resolve, int matched) = MeasureNarrow(spread);
            Console.WriteLine($"  {spread,10}   {resolve,7:F4}ms   {matched,7}");
        }

        Console.WriteLine();
        Console.WriteLine("  the same work as a native body, which has no JIT to warm up:");
        Console.WriteLine("  archetypes      total   ns/entity");

        foreach (int spread in Spreads)
        {
            double total = MeasureNative(spread);
            Console.WriteLine(
                $"  {spread,10}   {total,7:F4}ms   {total * 1_000_000 / EntityCount,7:F2}");
        }
    }

    private static readonly int[] Spreads = [1, 8, 64, 512];

    private static void Report<TTag>(int spread)
        where TTag : struct
    {
        (double resolve, double cold, double warm) = MeasureBoth<TTag>(spread);

        Console.WriteLine(
            $"  {spread,10}   {EntityCount / spread,10:N0}   {resolve,7:F4}ms   " +
            $"{cold * 1_000_000 / EntityCount,9:F2}   {warm * 1_000_000 / EntityCount,9:F2}");
    }

    /// <summary>
    /// Resolve on its own, then the whole frame cold and warm.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cold figure is not an artifact to be warmed away — it is what the first second of a
    /// game actually costs, and it depends sharply on archetype spread. A chunk of half a million
    /// rows makes the JIT replace the running loop with optimized code part way through, which is
    /// on-stack replacement; a chunk of a thousand rows never runs long enough to trigger that, so
    /// it waits for ordinary call-count tiering instead.
    /// </para>
    /// <para>
    /// The warm figure is what the engine costs once that has happened, and it is flat. Reporting
    /// only the cold one would say archetype spread is expensive, which is false. Reporting only
    /// the warm one would hide a real startup cliff.
    /// </para>
    /// </remarks>
    private static (double Resolve, double Cold, double Warm) MeasureBoth<TTag>(int spread)
        where TTag : struct
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        Spread(world, position, velocity, spread);

        using var query = world.CreateQuery(position.Write(), velocity.Read());

        void Frame()
        {
            using var chunks = query.Resolve();
            foreach (var chunk in chunks)
            {
                IntegrateChunk<TTag>(chunk);
            }
        }

        void ResolveOnly()
        {
            using var chunks = query.Resolve();
            GC.KeepAlive(chunks.Length);
        }

        for (int i = 0; i < ColdFrames; i++)
        {
            Frame();
        }

        double cold = Time(Frame);

        for (int i = 0; i < WarmFrames; i++)
        {
            Frame();
        }

        double warm = Time(Frame);

        for (int i = 0; i < ColdFrames; i++)
        {
            ResolveOnly();
        }

        return (Time(ResolveOnly), cold, warm);
    }

    /// <summary>
    /// A query matching exactly one archetype, in a world that has <paramref name="spread"/> of
    /// them.
    /// </summary>
    /// <remarks>
    /// The work is fixed — one table, the same rows — so anything the resolve figure does as the
    /// world widens is the cost of looking at tables that cannot match. Resolution walks every
    /// table in the world rather than an index of matching ones, so this is where that would show.
    /// </remarks>
    private static (double Resolve, int Matched) MeasureNarrow(int spread)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        ComponentType<Marker>[] markers = Spread(world, position, velocity, spread);

        using var query = world.CreateQuery([position.Read()], [markers[0].With()]);

        int matched = 0;
        void Frame()
        {
            using var chunks = query.Resolve();
            matched = chunks.Length;
        }

        for (int i = 0; i < ColdFrames; i++)
        {
            Frame();
        }

        return (Time(Frame), matched);
    }

    /// <summary>The same work in Rust, over the same chunks.</summary>
    private static double MeasureNative(int spread)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        Spread(world, position, velocity, spread);

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);

        for (int i = 0; i < ColdFrames; i++)
        {
            schedule.Run(DeltaTime);
        }

        var timer = Stopwatch.StartNew();
        for (int i = 0; i < MeasuredFrames; i++)
        {
            schedule.Run(DeltaTime);
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / MeasuredFrames;
    }

    /// <summary>
    /// Spawns the population as <paramref name="spread"/> distinct archetypes.
    /// </summary>
    /// <remarks>
    /// Each archetype gets its own marker component, registered under its own name. Registration
    /// makes a new component every time regardless of the CLR type, so the same one-byte struct
    /// produces as many distinct components as it is registered under names.
    /// </remarks>
    private static ComponentType<Marker>[] Spread(
        World world,
        ComponentType<Position> position,
        ComponentType<Velocity> velocity,
        int spread)
    {
        var markers = new ComponentType<Marker>[spread];
        int each = EntityCount / spread;

        for (int i = 0; i < spread; i++)
        {
            markers[i] = world.RegisterComponent<Marker>($"Marker{i}");
            world.Spawn(each, position.Id, velocity.Id, markers[i].Id);
        }

        return markers;
    }

    private static double Time(Action frame)
    {
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < MeasuredFrames; i++)
        {
            frame();
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / MeasuredFrames;
    }

    /// <summary>
    /// The per-chunk loop, generic so each archetype spread gets its own compiled method.
    /// </summary>
    /// <remarks>
    /// <typeparamref name="TTag"/> is never used. It is a value type, so the runtime compiles a
    /// separate instantiation for each one and each warms up independently — which is the only way
    /// to measure a cold loop four times in one process.
    /// </remarks>
    private static void IntegrateChunk<TTag>(Chunk chunk)
        where TTag : struct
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

    private struct Tag0;

    private struct Tag1;

    private struct Tag2;

    private struct Tag3;

    /// <summary>One byte, so an archetype can be distinguished without changing its weight.</summary>
    /// <remarks>
    /// Never read or written: it exists to put entities in different tables, which is the whole
    /// point of the measurement.
    /// </remarks>
    public struct Marker
    {
#pragma warning disable CS0649
        public byte Value;
#pragma warning restore CS0649
    }
}
