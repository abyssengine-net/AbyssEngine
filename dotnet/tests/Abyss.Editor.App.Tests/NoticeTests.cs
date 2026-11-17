using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// The line along the bottom, and the two different jobs it has.
/// </summary>
/// <remarks>
/// Most of the time it is a readout — what is drawn, how many entities, how many triangles —
/// rewritten several times a second. For a few seconds after somebody does something it is a
/// sentence about what happened, which the readout must not write over before it can be read.
/// </remarks>
public sealed class NoticeTests
{
    /// <summary>A clock a test moves by hand.</summary>
    private sealed class Hand
    {
        public DateTimeOffset Now { get; set; } = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Read() => Now;

        public void Pass(int seconds) => Now = Now.AddSeconds(seconds);
    }

    /// <summary>With nothing to say, the readout is what shows.</summary>
    [Fact]
    public void TheReadoutShowsWhenThereIsNoNotice()
    {
        var notice = new Notice(new Hand().Read);

        Assert.False(notice.Saying);
        Assert.Equal("400 drawn", notice.Over("400 drawn"));
    }

    /// <summary>A notice covers the readout, and the readout comes back.</summary>
    /// <remarks>
    /// The whole point: the readout is true several times a second and what somebody has just done
    /// is true once, so for a few seconds the once wins.
    /// </remarks>
    [Fact]
    public void ANoticeCoversTheReadoutAndThenStops()
    {
        var clock = new Hand();
        var notice = new Notice(clock.Read);

        notice.Say("saved 582 entities to scene.scene");

        Assert.True(notice.Saying);
        Assert.Equal("saved 582 entities to scene.scene", notice.Over("400 drawn"));

        clock.Pass(3);
        Assert.Equal("saved 582 entities to scene.scene", notice.Over("400 drawn"));

        clock.Pass(4);
        Assert.False(notice.Saying);
        Assert.Equal("400 drawn", notice.Over("400 drawn"));
    }

    /// <summary>A second notice replaces the first rather than waiting behind it.</summary>
    /// <remarks>
    /// A queue would show somebody the answer to the question before last, which is worse than
    /// showing them nothing.
    /// </remarks>
    [Fact]
    public void TheNewestNoticeWins()
    {
        var clock = new Hand();
        var notice = new Notice(clock.Read);

        notice.Say("waiting for a file...");
        clock.Pass(2);
        notice.Say("opened scene.scene: 582 entities");

        Assert.Equal("opened scene.scene: 582 entities", notice.Over("400 drawn"));

        // And its own patience starts again, rather than inheriting what was left of the first's.
        clock.Pass(5);
        Assert.True(notice.Saying);
    }

    /// <summary>A canceled dialog takes its notice down at once rather than leaving it up.</summary>
    [Fact]
    public void ClearingStopsSayingAnything()
    {
        var notice = new Notice(new Hand().Read);

        notice.Say("waiting for a file...");
        notice.Clear();

        Assert.False(notice.Saying);
        Assert.Equal("400 drawn", notice.Over("400 drawn"));
    }
}

/// <summary>
/// The queue between a panel and the world.
/// </summary>
public sealed class HostTests
{
    /// <summary>Work posted from another thread arrives, all of it.</summary>
    /// <remarks>
    /// <b>Why this is not obvious.</b> Everything else the editor posts comes from the frame thread
    /// and is drained on it a few lines later, which needs no synchronization at all. A file dialog
    /// runs on a thread of its own so that the editor keeps drawing while it is up, and it posts
    /// from there. One writer somewhere else is enough.
    /// </remarks>
    [Fact]
    public void WorkPostedFromAnotherThreadArrives()
    {
        var host = new Host();
        const int Posts = 500;

        using var started = new ManualResetEventSlim();
        var writer = new Thread(() =>
        {
            started.Wait();
            for (int at = 0; at < Posts; at++)
            {
                host.Post(_ => { });
            }
        });

        writer.Start();
        started.Set();
        writer.Join();

        using World world = World.Create();

        int drained = 0;
        var counter = new Host();
        for (int at = 0; at < Posts; at++)
        {
            counter.Post(_ => drained++);
        }

        counter.Drain(world);
        Assert.Equal(Posts, drained);

        // And the real one drains without throwing, which is what a torn queue would do.
        host.Drain(world);
        Assert.Null(host.Failure);
    }

    /// <summary>A panel's mistake does not take the editor down, and is reported.</summary>
    [Fact]
    public void WorkThatThrowsIsReportedRatherThanFatal()
    {
        var host = new Host();
        using World world = World.Create();

        host.Post(_ => throw new InvalidOperationException("the panel was wrong"));
        host.Post(_ => { });

        host.Drain(world);

        Assert.Equal("the panel was wrong", host.Failure);
    }
}
