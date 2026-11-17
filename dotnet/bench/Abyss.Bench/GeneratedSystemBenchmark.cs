using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Compares the three ways of writing the same system, to find out what the ergonomics cost.
/// </summary>
/// <remarks>
/// <para>
/// The generator's per-entity form is by far the nicest to write — the body handles one entity
/// and never mentions chunks or spans — but it calls a method per entity, and a per-entity call
/// that fails to inline over 500,000 entities would be ruinous. That has to be measured rather
/// than assumed.
/// </para>
/// <para>
/// All three run the identical arithmetic. Any difference is the cost of the shape, not the work.
/// </para>
/// </remarks>
internal static partial class GeneratedSystemBenchmark
{
    private const int EntityCount = 500_000;
    private const int WarmupFrames = 20;
    private const int MeasuredFrames = 100;
    private const float DeltaTime = 1f / 60f;

    /// <summary>
    /// Per-entity form, written the way the generator's ABYSS010 warning asks for.
    /// </summary>
    [AbyssSystem(Name = "Generated.PerEntity")]
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void IntegratePerEntity(ref Position position, in Velocity velocity, in SystemContext context)
    {
        position.X += velocity.X * context.DeltaTime;
        position.Y += velocity.Y * context.DeltaTime;
        position.Z += velocity.Z * context.DeltaTime;
    }

    /// <summary>Per-chunk form: the generator resolves the spans and this writes the loop.</summary>
    [AbyssSystem(Name = "Generated.PerChunk")]
    private static void IntegratePerChunk(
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

    /// <summary>
    /// Deliberately missing the inlining attribute, so the cost the warning prevents stays
    /// measured rather than remembered.
    /// </summary>
#pragma warning disable ABYSS010 // The whole point of this variant is to be the slow one.
    [AbyssSystem(Name = "Generated.PerEntityNotInlined")]
    private static void IntegratePerEntityNotInlined(
        ref Position position,
        in Velocity velocity,
        in SystemContext context)
    {
        position.X += velocity.X * context.DeltaTime;
        position.Y += velocity.Y * context.DeltaTime;
        position.Z += velocity.Z * context.DeltaTime;
    }
#pragma warning restore ABYSS010

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== generated systems vs hand-written ===");
        Console.WriteLine($"{EntityCount:N0} entities, identical arithmetic in all three");

        double perEntity = Measure(static (schedule, position, velocity) =>
            AddIntegratePerEntity(schedule, position, velocity));

        double perChunk = Measure(static (schedule, position, velocity) =>
            AddIntegratePerChunk(schedule, position, velocity));

        double perEntityNotInlined = Measure(static (schedule, position, velocity) =>
            AddIntegratePerEntityNotInlined(schedule, position, velocity));

        double handWritten = Measure(static (schedule, position, velocity) =>
            schedule.Add("HandWritten", [position.Write(), velocity.Read()], HandWritten));

        Console.WriteLine();
        Console.WriteLine($"  hand-written schedule system   {handWritten,8:F4} ms/frame");
        Console.WriteLine($"  generated, per-chunk form      {perChunk,8:F4} ms/frame  " +
                          $"({perChunk / handWritten,5:F2}x)");
        Console.WriteLine($"  generated, per-entity form     {perEntity,8:F4} ms/frame  " +
                          $"({perEntity / handWritten,5:F2}x)");
        Console.WriteLine($"  generated, per-entity (no attr) {perEntityNotInlined,8:F4} ms/frame  " +
                          $"({perEntityNotInlined / handWritten,5:F2}x)");
    }

    private static void HandWritten(SystemContext context)
    {
        foreach (var chunk in context.Chunks)
        {
            HandWrittenChunk(chunk, context.DeltaTime);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void HandWrittenChunk(Chunk chunk, float dt)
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

    private static double Measure(
        Action<Schedule, ComponentType<Position>, ComponentType<Velocity>> register)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(EntityCount, position, velocity);

        using (var seed = world.CreateQuery(velocity.Write()))
        {
            using var chunks = seed.Resolve();
            foreach (var chunk in chunks)
            {
                chunk.GetSpan<Velocity>(0).Fill(new Velocity { X = 1f, Y = 2f, Z = 3f });
            }
        }

        using var schedule = new Schedule(world);
        register(schedule, position, velocity);

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            schedule.Run(DeltaTime);
        }

        var timer = new Stopwatch();
        double total = 0;

        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            timer.Restart();
            schedule.Run(DeltaTime);
            timer.Stop();
            total += timer.Elapsed.TotalMilliseconds;
        }

        return total / MeasuredFrames;
    }
}
