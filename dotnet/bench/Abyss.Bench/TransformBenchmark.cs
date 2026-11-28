using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures transform propagation, and what it costs to have a hosted system in a frame.
/// </summary>
/// <remarks>
/// <para>
/// Three separate questions. The first is how fast the traversal is: it is the one place the
/// per-entity random access this architecture avoids everywhere else actually happens, and it is
/// now Bevy's own code rather than this repository's - so the number says what adopting upstream
/// bought or cost.
/// </para>
/// <para>
/// The second is what the <i>in-schedule</i> resolve costs, which is a different system answering
/// a different question: recompute now, from scratch, with no change detection. The gap between
/// the two is the price of asking for an answer earlier than the frame naturally produces one.
/// </para>
/// <para>
/// The third matters most for the design: a hosted system is a <b>barrier</b>, because running it
/// takes the world exclusively. That is a real cost paid by every other system in the frame, and
/// the point of measuring it is to know how big it is rather than to assume it is small.
/// </para>
/// </remarks>
internal static class TransformBenchmark
{
    private const int Roots = 20_000;
    private const int ChildrenPerRoot = 4;
    private const int WarmupFrames = 10;
    private const int MeasuredFrames = 50;
    private const float DeltaTime = 1f / 60f;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== transform propagation ===");

        int total = Roots * (1 + ChildrenPerRoot);
        Console.WriteLine($"{Roots:N0} roots x {ChildrenPerRoot} children = {total:N0} entities");
        Console.WriteLine();

        double still = MeasurePropagation(moving: false);
        double moving = MeasurePropagation(moving: true);

        Console.WriteLine("  propagation, in Bevy's PostUpdate:");
        Console.WriteLine($"    nothing moved         {still,8:F4} ms/frame");
        Console.WriteLine($"    every transform moved {moving,8:F4} ms/frame  ({moving / still,5:F1}x)");
        Console.WriteLine($"    of which the C# mover {MeasureMover(),8:F4} ms/frame");

        Console.WriteLine();
        Console.WriteLine("  the in-schedule resolve, which has no change detection:");
        Console.WriteLine($"    nothing moved         {MeasureResolve(moving: false),8:F4} ms/frame");
        Console.WriteLine($"    every transform moved {MeasureResolve(moving: true),8:F4} ms/frame");

        Console.WriteLine();
        Console.WriteLine("  with three C# systems alongside it:");
        MeasureBarrier();
    }

    /// <summary>
    /// Propagation over a scene that is standing still, and one where every root moves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The gap between the two is what change detection buys. A game's scene is mostly static
    /// from frame to frame - the walls do not move - so the still case is the one that decides
    /// whether having a transform hierarchy costs anything at all.
    /// </para>
    /// <para>
    /// The frame here is the managed schedule <i>and</i> a Bevy frame, because that is what a
    /// frame is now: propagation lives in Bevy's <c>PostUpdate</c>. An empty Bevy frame costs
    /// about 0.6 microseconds, so what this measures is propagation and the mover.
    /// </para>
    /// </remarks>
    private static double MeasurePropagation(bool moving)
    {
        using var world = World.Create();
        var transform = world.Transform();
        BuildHierarchy(world);

        using var schedule = new Schedule(world);
        if (moving)
        {
            AddMover(schedule, transform);
        }

        return Measure(() =>
        {
            schedule.Run(DeltaTime);
            world.RunBevyFrame();
        });
    }

    /// <summary>
    /// The same scene resolved inside the managed schedule instead, which is the thorough form.
    /// </summary>
    /// <remarks>
    /// There is no change detection in it: it walks every matching entity's ancestors and
    /// recomputes, so the still and moving figures should land on top of each other. That is the
    /// point of measuring both - a difference would mean it was skipping something.
    /// </remarks>
    private static double MeasureResolve(bool moving)
    {
        using var world = World.Create();
        var transform = world.Transform();
        BuildHierarchy(world);

        using var schedule = new Schedule(world);
        if (moving)
        {
            AddMover(schedule, transform);
        }

        schedule.AddHosted(EngineSystems.ResolveTransforms);
        return Measure(() => schedule.Run(DeltaTime));
    }

    /// <summary>The mover on its own, so its cost can be subtracted from the moving figure.</summary>
    private static double MeasureMover()
    {
        using var world = World.Create();
        var transform = world.Transform();
        BuildHierarchy(world);

        using var schedule = new Schedule(world);
        AddMover(schedule, transform);

        return Measure(() => schedule.Run(DeltaTime));
    }

    private static void AddMover(Schedule schedule, ComponentType<Transform> transform)
    {
        schedule.Add("Move", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local.TranslationX += 0.01f;
                }
            }
        });
    }

    /// <summary>
    /// The same schedule with and without the barrier, so the difference is the barrier.
    /// </summary>
    /// <remarks>
    /// The three C# systems touch disjoint components and would otherwise all overlap. Adding a
    /// hosted system forces the frame into three sequential steps regardless, because nothing may
    /// be in flight while the world is held exclusively.
    /// </remarks>
    private static void MeasureBarrier()
    {
        double without = MeasureMixed(hosted: false);
        double with = MeasureMixed(hosted: true);

        Console.WriteLine($"    parallel, no barrier   {without,8:F4} ms/frame");
        Console.WriteLine($"    parallel, with it      {with,8:F4} ms/frame  (+{with - without,6:F4} ms)");
    }

    private static double MeasureMixed(bool hosted)
    {
        using var world = World.Create();
        var transform = world.Transform();
        BuildHierarchy(world);

        var health = world.RegisterComponent<Health>();
        var velocity = world.RegisterComponent<Velocity>();
        var extra = world.CreateArchetype(health.Id, velocity.Id);

        // Every entity also gets the two components the C# systems work on, so those systems have
        // the same amount of work to do in both arrangements.
        var commands = world.CreateCommandBuffer();
        commands.AddComponents(extra, EntitiesOf(world, transform));
        world.Apply(commands);

        using var schedule = new Schedule(world);

        schedule.Add("Regen", [health.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Health h in chunk.GetSpan<Health>(0))
                {
                    h.Current = Math.Min(h.Current + 1, 100);
                }
            }
        });

        schedule.Add("Drag", [velocity.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Velocity v in chunk.GetSpan<Velocity>(0))
                {
                    v.X *= 0.99f;
                }
            }
        });

        schedule.Add("Spin", [transform.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Transform local in chunk.GetSpan<Transform>(0))
                {
                    local.TranslationX += 0.01f;
                }
            }
        });

        if (hosted)
        {
            schedule.AddHosted(EngineSystems.ResolveTransforms);
        }

        return Measure(() => schedule.RunParallel(DeltaTime));
    }

    private static double Measure(Action frame)
    {
        for (int i = 0; i < WarmupFrames; i++)
        {
            frame();
        }

        var timer = Stopwatch.StartNew();
        for (int i = 0; i < MeasuredFrames; i++)
        {
            frame();
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / MeasuredFrames;
    }

    /// <summary>Builds a one-deep hierarchy through the command buffer, as a game would.</summary>
    private static void BuildHierarchy(World world)
    {
        var transform = world.Transform();
        var global = world.GlobalTransform();
        var node = world.CreateArchetype(transform.Id, global.Id);

        var commands = world.CreateCommandBuffer();

        var parents = commands.Spawn(node, Roots);
        parents.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] roots = parents.Entities.ToArray();

        world.Apply(commands);

        var kids = commands.Spawn(node, Roots * ChildrenPerRoot);
        kids.GetSpan<Transform>(0).Fill(Transform.Identity);
        ulong[] children = kids.Entities.ToArray();
        world.Apply(commands);

        var assigned = new ulong[children.Length];
        for (int i = 0; i < children.Length; i++)
        {
            assigned[i] = roots[i / ChildrenPerRoot];
        }

        commands.SetParent(children, assigned);
        world.Apply(commands);
    }

    private static ulong[] EntitiesOf(World world, ComponentType<Transform> transform)
    {
        using var query = world.CreateQuery(transform.Read());
        using var chunks = query.Resolve();

        List<ulong> ids = [];
        foreach (var chunk in chunks)
        {
            ids.AddRange(chunk.Entities.ToArray());
        }

        return [.. ids];
    }
}
