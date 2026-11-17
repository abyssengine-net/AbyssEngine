using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures creating entities at runtime, which is what deferred commands exist to make possible.
/// </summary>
/// <remarks>
/// The question a game asks is not "can I spawn" but "how many can I spawn in a frame before it
/// costs me". Recording is pure managed memory writes; the whole buffer crosses the boundary once,
/// so the per-entity cost is a memcpy plus Bevy's own insert.
/// </remarks>
internal static class SpawnBenchmark
{
    private const int PerFrame = 10_000;
    private const int WarmupFrames = 5;
    private const int MeasuredFrames = 30;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== runtime entity creation ===");

        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var archetype = world.CreateArchetype(position, velocity);

        var commands = world.CreateCommandBuffer();

        double recordTotal = 0;
        double applyTotal = 0;
        var timer = new Stopwatch();

        for (int frame = 0; frame < WarmupFrames + MeasuredFrames; frame++)
        {
            timer.Restart();
            var batch = commands.Spawn(archetype, PerFrame);
            Span<Position> positions = batch.GetSpan<Position>(0);
            Span<Velocity> velocities = batch.GetSpan<Velocity>(1);
            for (int i = 0; i < PerFrame; i++)
            {
                positions[i] = new Position { X = i, Y = 0f, Z = 0f };
                velocities[i] = new Velocity { X = 0f, Y = -9.81f, Z = 0f };
            }

            timer.Stop();
            double record = timer.Elapsed.TotalMilliseconds;

            timer.Restart();
            world.Apply(commands);
            timer.Stop();
            double apply = timer.Elapsed.TotalMilliseconds;

            if (frame >= WarmupFrames)
            {
                recordTotal += record;
                applyTotal += apply;
            }
        }

        double record_ = recordTotal / MeasuredFrames;
        double apply_ = applyTotal / MeasuredFrames;

        Console.WriteLine($"{PerFrame:N0} entities created per frame, {MeasuredFrames} frames measured");
        Console.WriteLine($"  record (managed)   {record_,8:F4} ms   {record_ * 1_000_000 / PerFrame,7:F1} ns/entity");
        Console.WriteLine($"  apply (native)     {apply_,8:F4} ms   {apply_ * 1_000_000 / PerFrame,7:F1} ns/entity");
        Console.WriteLine($"  total              {record_ + apply_,8:F4} ms");
        Console.WriteLine($"  world now holds    {world.EntityCount:N0} entities");
    }
}
