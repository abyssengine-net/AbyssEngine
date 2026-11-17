using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Bench;

/// <summary>
/// Measures a native system against a C# one doing identical work in the same schedule.
/// </summary>
/// <remarks>
/// <para>
/// The interesting question is not "is Rust fast". It is how much a native system costs
/// <i>relative to</i> a C# one once both are going through the same chunks, the same scheduler and
/// the same per-frame resolve — because that difference is the entire argument for writing engine
/// work in Rust rather than in the scripting language.
/// </para>
/// <para>
/// All four forms run here in one process, against worlds built the same way, so the comparison is
/// not across runs or machines. The three managed variants exist to say <i>why</i> any gap is
/// there rather than leaving it to be attributed to "Rust is faster".
/// </para>
/// </remarks>
internal static class NativeSystemBenchmark
{
    private const int EntityCount = 500_000;
    private const int WarmupFrames = 20;
    private const int MeasuredFrames = 100;
    private const float DeltaTime = 1f / 60f;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== native system vs C# system ===");
        Console.WriteLine($"{EntityCount:N0} entities, identical arithmetic, same schedule");
        Console.WriteLine();

        double native = Measure(Form.Native);
        double managed = Measure(Form.Managed);
        double flat = Measure(Form.ManagedFlat);
        double simd = Measure(Form.ManagedSimd);

        Console.WriteLine($"  native body (Rust)   {native,8:F4} ms/frame");
        Console.WriteLine($"  C# body, per field   {managed,8:F4} ms/frame  ({managed / native,5:F2}x)");
        Console.WriteLine($"  C# body, flat lanes  {flat,8:F4} ms/frame  ({flat / native,5:F2}x)");
        Console.WriteLine($"  C# body, hand SIMD   {simd,8:F4} ms/frame  ({simd / native,5:F2}x)");

        Console.WriteLine();
        Console.WriteLine("  a mixed frame, native writer then C# reader of the same component:");
        MeasureMixed();
    }

    /// <summary>Which of the four bodies to measure.</summary>
    private enum Form
    {
        /// <summary>The engine's built-in Rust body.</summary>
        Native,

        /// <summary>C#, written the way gameplay code is: field by field on the struct.</summary>
        Managed,

        /// <summary>
        /// C#, reinterpreting the columns as flat <c>float</c> lanes — the same loop shape the
        /// native body has. The control that separates language from loop shape.
        /// </summary>
        ManagedFlat,

        /// <summary>
        /// C#, flat lanes with explicit <see cref="System.Numerics.Vector{T}"/> SIMD. The control
        /// that says whether the native body's advantage is auto-vectorization.
        /// </summary>
        ManagedSimd,
    }

    private static double Measure(Form form)
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        world.Spawn(EntityCount, position, velocity);

        using var schedule = new Schedule(world);
        switch (form)
        {
            case Form.Native:
                schedule.AddNative(
                    "Integrate",
                    NativeBody.Integrate,
                    [position.Write(), velocity.Read()]);
                break;

            case Form.Managed:
                schedule.Add("Integrate", [position.Write(), velocity.Read()], static context =>
                {
                    foreach (var chunk in context.Chunks)
                    {
                        Integrate(
                            chunk.GetSpan<Position>(0),
                            chunk.GetReadOnlySpan<Velocity>(1),
                            context.DeltaTime);
                    }
                });
                break;

            case Form.ManagedFlat:
                schedule.Add("Integrate", [position.Write(), velocity.Read()], static context =>
                {
                    foreach (var chunk in context.Chunks)
                    {
                        IntegrateFlat(
                            MemoryMarshal.Cast<Position, float>(chunk.GetSpan<Position>(0)),
                            MemoryMarshal.Cast<Velocity, float>(chunk.GetReadOnlySpan<Velocity>(1)),
                            context.DeltaTime);
                    }
                });
                break;

            default:
                schedule.Add("Integrate", [position.Write(), velocity.Read()], static context =>
                {
                    foreach (var chunk in context.Chunks)
                    {
                        IntegrateSimd(
                            MemoryMarshal.Cast<Position, float>(chunk.GetSpan<Position>(0)),
                            MemoryMarshal.Cast<Velocity, float>(chunk.GetReadOnlySpan<Velocity>(1)),
                            context.DeltaTime);
                    }
                });
                break;
        }

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            schedule.Run(DeltaTime);
        }

        var timer = Stopwatch.StartNew();
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            schedule.Run(DeltaTime);
        }

        timer.Stop();
        return timer.Elapsed.TotalMilliseconds / MeasuredFrames;
    }

    /// <summary>
    /// A frame where a native system and a C# system share a component, so the conflict analysis
    /// has to order them — the case the whole design exists for.
    /// </summary>
    private static void MeasureMixed()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        var velocity = world.RegisterComponent<Velocity>();
        var health = world.RegisterComponent<Health>();
        world.Spawn(EntityCount, position, velocity, health);

        using var schedule = new Schedule(world);
        schedule.AddNative("Integrate", NativeBody.Integrate, [position.Write(), velocity.Read()]);

        // Reads what the native system wrote, so the two are serialized.
        schedule.Add("Bounds", [position.Read()], static context =>
        {
            float far = 0f;
            foreach (var chunk in context.Chunks)
            {
                foreach (ref readonly Position p in chunk.GetReadOnlySpan<Position>(0))
                {
                    far = Math.Max(far, p.X);
                }
            }

            GC.KeepAlive(far);
        });

        // Touches nothing the others do, so it is free to overlap both.
        schedule.Add("Regen", [health.Write()], static context =>
        {
            foreach (var chunk in context.Chunks)
            {
                foreach (ref Health h in chunk.GetSpan<Health>(0))
                {
                    h.Current = Math.Min(h.Current + 1, h.Max);
                }
            }
        });

        schedule.Build();

        for (int frame = 0; frame < WarmupFrames; frame++)
        {
            schedule.RunParallel(DeltaTime);
        }

        var timer = Stopwatch.StartNew();
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            schedule.Run(DeltaTime);
        }

        timer.Stop();
        double sequential = timer.Elapsed.TotalMilliseconds / MeasuredFrames;

        timer.Restart();
        for (int frame = 0; frame < MeasuredFrames; frame++)
        {
            schedule.RunParallel(DeltaTime);
        }

        timer.Stop();
        double parallel = timer.Elapsed.TotalMilliseconds / MeasuredFrames;

        Console.WriteLine($"    sequential         {sequential,8:F4} ms/frame");
        Console.WriteLine($"    parallel           {parallel,8:F4} ms/frame  ({sequential / parallel,5:F2}x)");
        Console.WriteLine($"    critical path      {schedule.CriticalPathLength} systems of {schedule.Count}");
    }

    /// <summary>
    /// The managed side of the comparison, in its own method so the JIT sees the same shape the
    /// other benchmarks measure rather than a loop inlined into a delegate body.
    /// </summary>
    private static void Integrate(
        Span<Position> positions,
        ReadOnlySpan<Velocity> velocities,
        float deltaTime)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i].X += velocities[i].X * deltaTime;
            positions[i].Y += velocities[i].Y * deltaTime;
            positions[i].Z += velocities[i].Z * deltaTime;
        }
    }

    /// <summary>
    /// The same arithmetic over flat lanes, which is the shape the native body works in.
    /// </summary>
    /// <remarks>
    /// A three-<c>float</c> component is twelve bytes of <c>float</c> whichever way it is read, so
    /// this produces identical results. It exists to say whether the native body's advantage comes
    /// from being Rust or from the loop it happens to be written as.
    /// </remarks>
    private static void IntegrateFlat(
        Span<float> positions,
        ReadOnlySpan<float> velocities,
        float deltaTime)
    {
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] += velocities[i] * deltaTime;
        }
    }

    /// <summary>
    /// The same arithmetic again, vectorized by hand.
    /// </summary>
    /// <remarks>
    /// The control for the hypothesis that the native body's advantage is auto-vectorization:
    /// LLVM widens its loop and RyuJIT does not. If that is the whole story, this should land
    /// close to the native figure.
    /// </remarks>
    private static void IntegrateSimd(
        Span<float> positions,
        ReadOnlySpan<float> velocities,
        float deltaTime)
    {
        int width = Vector<float>.Count;
        var scale = new Vector<float>(deltaTime);
        int i = 0;

        for (; i <= positions.Length - width; i += width)
        {
            Vector<float> p = new Vector<float>(positions.Slice(i, width));
            Vector<float> v = new Vector<float>(velocities.Slice(i, width));
            (p + (v * scale)).CopyTo(positions.Slice(i, width));
        }

        for (; i < positions.Length; i++)
        {
            positions[i] += velocities[i] * deltaTime;
        }
    }
}
