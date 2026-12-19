using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>Work done once each frame on the engine's thread until it says it is done.</summary>
public sealed class EveryFrameTests : IDisposable
{
    private static readonly TimeSpan OneFrame = TimeSpan.FromSeconds(1.0 / 60);

    private readonly World _world = World.Create();

    public void Dispose() => _world.Dispose();

    /// <summary>
    /// Work runs once each frame from the frame after it was given, in the order given, with the time since the
    /// frame before, until it says it is done, which ends its task; work it gives runs from the next frame.
    /// </summary>
    [Fact]
    public void WorkRunsOnceAFrameUntilItIsDone()
    {
        var frames = new EveryFrame();
        Assert.False(frames.Busy);

        List<string> ran = [];
        TimeSpan waited = TimeSpan.Zero;
        Task? later = null;
        Task three = frames.Run((world, delta) =>
        {
            Assert.Same(_world, world);
            waited += delta;
            ran.Add("three");
            later ??= frames.Run((_, _) =>
            {
                ran.Add("later");
                return true;
            });
            return ran.Count(each => each == "three") == 3;
        });
        Task one = frames.Run((_, _) =>
        {
            ran.Add("one");
            return true;
        });
        Assert.True(frames.Busy);
        Assert.Empty(ran);

        frames.Frame(_world, OneFrame);
        Assert.Equal(["three", "one"], ran);
        Assert.True(one.IsCompletedSuccessfully);
        Assert.False(three.IsCompleted);
        Assert.False(later!.IsCompleted);

        frames.Frame(_world, OneFrame);
        frames.Frame(_world, OneFrame);
        Assert.Equal(["three", "one", "three", "later", "three"], ran);
        Assert.True(three.IsCompletedSuccessfully);
        Assert.True(later.IsCompletedSuccessfully);
        Assert.Equal(OneFrame * 3, waited);
        Assert.False(frames.Busy);

        frames.Frame(_world, OneFrame);
        Assert.Equal(5, ran.Count);
    }

    /// <summary>Work that throws ends there, its task faulted with what it threw; the rest goes on.</summary>
    [Fact]
    public async Task WorkThatThrowsEndsAlone()
    {
        var frames = new EveryFrame();
        int counted = 0;
        Task failing = frames.Run((_, _) => throw new InvalidOperationException("the player is gone"));
        Task counting = frames.Run((_, _) => ++counted == 2);

        frames.Frame(_world, OneFrame);
        Assert.Equal("the player is gone", (await Assert.ThrowsAsync<InvalidOperationException>(() => failing)).Message);
        Assert.False(counting.IsCompleted);

        frames.Frame(_world, OneFrame);
        Assert.True(counting.IsCompletedSuccessfully);
        Assert.False(frames.Busy);
    }
}
