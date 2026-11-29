using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core.Tests;

/// <summary>
/// Covers running a frame of Bevy's own schedule from the managed side.
/// </summary>
/// <remarks>
/// The world is a Bevy <c>App</c>, not a bare <c>World</c>, since everything Bevy adds above the ECS
/// (windowing, rendering, assets, audio) is a plugin, and plugins live in an app;
/// <see cref="World.RunBevyFrame"/> advances the schedules they install. What these test is that it is
/// still a call: C# decides when a frame happens and what is in it.
/// </remarks>
public sealed class BevyFrameTests
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Position
    {
        public float X;
        public float Y;
        public float Z;
    }

    [Fact]
    public void ABevyFrameRunsAndReportsThatItDid()
    {
        using var world = World.Create();

        Assert.True(world.RunBevyFrame());
    }

    /// <summary>
    /// A Bevy frame may restructure the world, so chunks resolved before it are refused after.
    /// </summary>
    [Fact]
    public void ABevyFrameInvalidatesOutstandingChunks()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(4, position);

        using var query = world.CreateQuery(position.Read());
        var chunks = query.Resolve();
        Assert.Equal(4, chunks.EntityCount);

        ulong before = world.Version;
        world.RunBevyFrame();
        Assert.NotEqual(before, world.Version);

        // The same collection, now stale. Nothing changed on the managed side; the world moved
        // underneath it, which is exactly what the version stamp exists to notice.
        InvalidOperationException? caught = null;
        try
        {
            _ = chunks[0].Entities;
        }
        catch (InvalidOperationException error)
        {
            caught = error;
        }

        Assert.NotNull(caught);
        Assert.Contains("structural change", caught.Message);
    }

    /// <summary>
    /// The managed host drives its frames from inside Bevy's loop, using the same world.
    /// </summary>
    /// <remarks>
    /// This is how a windowed game runs: Bevy owns the thread and the game's frame is a callback. The
    /// callback fires from inside a Bevy system that holds the world, and the managed code immediately
    /// reaches back through the same handle. It is sound because nothing holds a Rust borrow across the
    /// callback, which Miri checks on the Rust side; this checks it end to end.
    /// </remarks>
    [Fact]
    public void TheHostDrivesItsFramesFromInsideBevysLoop()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();

        int frames = 0;
        int managedRuns = 0;
        var schedule = new Schedule(world);
        schedule.Add("Count", [position.Write()], _ => managedRuns++);

        int exit = world.RunFrameLoop(delta =>
        {
            frames++;

            // Everything a host-driven loop did, from inside Bevy's.
            world.Spawn(2, position);
            schedule.Run(delta);

            return frames == 3;
        });

        Assert.Equal(0, exit);
        Assert.Equal(3, frames);
        Assert.Equal(3, managedRuns);
    }

    /// <summary>
    /// The loop is terminal: afterwards the world is gone and says so.
    /// </summary>
    [Fact]
    public void TheWorldIsGoneOnceTheLoopEnds()
    {
        using var world = World.Create();

        world.RunFrameLoop(_ => true);

        var error = Assert.Throws<AbyssException>(() => world.RunBevyFrame());
        Assert.Equal(AbyssStatus.AppExited, error.Status);
    }

    /// <summary>
    /// An exception in the game's frame stops the loop and comes back out, rather than unwinding
    /// into Rust.
    /// </summary>
    /// <remarks>
    /// Deliberately unlike a throwing <i>system</i>, which is reported and skipped so the frame
    /// carries on. There is no other frame to carry on with, and a game whose every frame throws
    /// should stop rather than spin.
    /// </remarks>
    [Fact]
    public void AnExceptionInTheFrameStopsTheLoopAndIsRethrown()
    {
        using var world = World.Create();
        int frames = 0;

        var error = Assert.Throws<InvalidOperationException>(() => world.RunFrameLoop(_ =>
        {
            frames++;
            throw new NotSupportedException("the game's frame failed");
        }));

        Assert.Equal(1, frames);
        Assert.IsType<NotSupportedException>(error.InnerException);
        Assert.Contains("the game's frame failed", error.InnerException!.Message);
    }

    /// <summary>
    /// Bevy's frame and the managed schedule are separate things, and neither runs the other.
    /// </summary>
    /// <remarks>
    /// The claim that matters for the architecture: adopting Bevy's app did not hand it the frame.
    /// A managed schedule run advances only managed systems, and a Bevy frame advances only Bevy's -
    /// so a game composes them itself rather than being composed by one of them.
    /// </remarks>
    [Fact]
    public void TheManagedScheduleAndBevysFrameAreIndependent()
    {
        using var world = World.Create();
        var position = world.RegisterComponent<Position>();
        world.Spawn(2, position);

        int managedRuns = 0;
        var schedule = new Schedule(world);
        schedule.Add("Count", [position.Write()], _ => managedRuns++);

        world.RunBevyFrame();
        world.RunBevyFrame();
        Assert.Equal(0, managedRuns);

        schedule.Run(1f / 60f);
        Assert.Equal(1, managedRuns);

        world.RunBevyFrame();
        Assert.Equal(1, managedRuns);
    }
}
