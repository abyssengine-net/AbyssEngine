using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures changing what existing entities <i>are</i> - adding and removing components at
/// runtime.
/// </summary>
/// <remarks>
/// <para>
/// This is a different cost from spawning, and worth knowing separately. A spawn writes an entity
/// into a table it is already destined for. An add or remove has to move one that is already
/// somewhere: copy every component it carries into a different table, fix up the row that backfills
/// the hole it left, and update its location. The work scales with what the entity <i>has</i>, not
/// with what is being added.
/// </para>
/// <para>
/// The same population is retagged every frame, so the two tables stay warm and the numbers are
/// the steady-state cost of the move rather than of growing storage.
/// </para>
/// </remarks>
internal static class RetagBenchmark
{
    private const int Population = 10_000;
    private const int WarmupFrames = 5;
    private const int MeasuredFrames = 30;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== runtime component add/remove ===");

        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var moving = world.CreateArchetype(velocity);

        world.Spawn(Population, position);

        // Gathered once: an entity keeps its id when it moves between tables, so these stay
        // correct for every frame below.
        ulong[] entities;
        using (var query = world.CreateQuery(position.Read()))
        {
            using var chunks = query.Resolve();
            entities = chunks[0].Entities.ToArray();
        }

        var commands = world.CreateCommandBuffer();

        double addTotal = 0;
        double removeTotal = 0;
        var timer = new Stopwatch();

        for (int frame = 0; frame < WarmupFrames + MeasuredFrames; frame++)
        {
            commands.AddComponents(moving, entities)
                .GetSpan<Velocity>(0)
                .Fill(new Velocity { X = 1f, Y = 0f, Z = 0f });

            timer.Restart();
            world.Apply(commands);
            timer.Stop();
            double add = timer.Elapsed.TotalMilliseconds;

            commands.RemoveComponents(moving, entities);

            timer.Restart();
            world.Apply(commands);
            timer.Stop();
            double remove = timer.Elapsed.TotalMilliseconds;

            if (frame >= WarmupFrames)
            {
                addTotal += add;
                removeTotal += remove;
            }
        }

        double add_ = addTotal / MeasuredFrames;
        double remove_ = removeTotal / MeasuredFrames;

        Console.WriteLine($"{Population:N0} entities retagged per frame, {MeasuredFrames} frames measured");
        Console.WriteLine($"  add one component  {add_,8:F4} ms   {add_ * 1_000_000 / Population,7:F1} ns/entity");
        Console.WriteLine($"  remove it again    {remove_,8:F4} ms   {remove_ * 1_000_000 / Population,7:F1} ns/entity");
        Console.WriteLine($"  world still holds  {world.EntityCount:N0} entities");
    }
}
