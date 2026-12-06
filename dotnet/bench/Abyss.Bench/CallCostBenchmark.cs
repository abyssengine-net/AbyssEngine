using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Core;
using Abyss.Native;

namespace Abyss.Bench;

/// <summary>
/// Measures what one call from C# into the engine costs, with and without .NET's GC transition.
/// </summary>
/// <remarks>
/// A plain P/Invoke switches the thread out of the collector's cooperative mode and back around the
/// call, so a collection can run while native code does. <see cref="SuppressGCTransitionAttribute"/>
/// skips that switch, which is only sound for a callee that is short and never blocks, locks or calls
/// back into .NET. The same two entry points are imported here both ways, so the difference is the
/// transition alone: <c>abyss_abi_version</c> returns a constant, and <c>abyss_world_version</c> is a
/// typical leaf, through the engine's panic guard, its world checks and an out pointer.
/// </remarks>
internal static unsafe partial class CallCostBenchmark
{
    private const int Calls = 20_000_000;
    private const int Rounds = 5;

    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("=== one call into the engine ===");

        nint world;
        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_world_create(null, &world));
        try
        {
            Report("managed call, not inlined", Best(static _ => Managed()));
            Report("abi_version", Best(static _ => AbiVersion()));
            Report("abi_version, no GC transition", Best(static _ => AbiVersionSuppressed()));
            Report("world_version", Best(w => WorldVersion(w), world));
            Report("world_version, no GC transition", Best(w => WorldVersionSuppressed(w), world));
            Report("world_version, the engine's binding", Best(w => WorldVersionBound(w), world));
        }
        finally
        {
            AbyssFfi.abyss_world_destroy(world);
        }

        // What a game's code calls: another entity's component read through the world, its type's
        // id found once and kept.
        using World game = World.Create();
        ComponentType<Position> position = game.RegisterComponent<Position>();
        game.Spawn(1, position);
        using Query query = game.CreateQuery(position.Read());
        ulong entity;
        using (ChunkCollection chunks = query.Resolve())
        {
            entity = chunks[0].Entities[0];
        }

        Report("world.TryRead<Position>", Best(_ => TryRead(game, entity)));
    }

    private static ulong TryRead(World world, ulong entity)
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            world.TryRead(entity, out Position at);
            sum += (ulong)at.X;
        }

        return sum;
    }

    private static void Report(string what, double nanoseconds) =>
        Console.WriteLine($"  {what,-34} {nanoseconds,6:F2} ns/call");

    /// <summary>The fastest of a few rounds, in nanoseconds a call: the others met interruptions.</summary>
    private static double Best(Func<nint, ulong> run, nint world = 0)
    {
        run(world);
        double best = double.MaxValue;
        for (int round = 0; round < Rounds; round++)
        {
            long started = Stopwatch.GetTimestamp();
            ulong sum = run(world);
            double elapsed = Stopwatch.GetElapsedTime(started).TotalNanoseconds;
            GC.KeepAlive(sum);
            best = Math.Min(best, elapsed / Calls);
        }

        return best;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static uint Constant() => 7;

    private static ulong Managed()
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            sum += Constant();
        }

        return sum;
    }

    private static ulong AbiVersion()
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            sum += abyss_abi_version();
        }

        return sum;
    }

    private static ulong AbiVersionSuppressed()
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            sum += abyss_abi_version_suppressed();
        }

        return sum;
    }

    private static ulong WorldVersion(nint world)
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            ulong version;
            abyss_world_version(world, &version);
            sum += version;
        }

        return sum;
    }

    private static ulong WorldVersionSuppressed(nint world)
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            ulong version;
            abyss_world_version_suppressed(world, &version);
            sum += version;
        }

        return sum;
    }

    /// <summary>Through <see cref="AbyssFfi"/>, which imports it as a leaf.</summary>
    private static ulong WorldVersionBound(nint world)
    {
        ulong sum = 0;
        for (int i = 0; i < Calls; i++)
        {
            ulong version;
            AbyssFfi.abyss_world_version(world, &version);
            sum += version;
        }

        return sum;
    }

    [LibraryImport(AbyssFfi.Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial uint abyss_abi_version();

    [LibraryImport(AbyssFfi.Library, EntryPoint = "abyss_abi_version")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    private static partial uint abyss_abi_version_suppressed();

    [LibraryImport(AbyssFfi.Library)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int abyss_world_version(nint world, ulong* outVersion);

    [LibraryImport(AbyssFfi.Library, EntryPoint = "abyss_world_version")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    [SuppressGCTransition]
    private static partial int abyss_world_version_suppressed(nint world, ulong* outVersion);
}
