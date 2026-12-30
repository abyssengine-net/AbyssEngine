namespace Abyss.Core.Tests;

/// <summary>A Mac's own Quit of a built game, as AppKit is answered when it asks whether the game may end.</summary>
public sealed class MacQuitTests
{
    /// <summary>
    /// A game that holds its quit is asked to quit and AppKit told no, <c>NSTerminateCancel</c> (0). One that holds
    /// none is not ended at once, which would skip its plugins' Stopping: it is asked to quit as its window's close
    /// asks it, and AppKit told to wait for the answer, <c>NSTerminateLater</c> (2).
    /// </summary>
    [Fact]
    public void AMacsQuitAsksTheGameAndWaitsForItWhileItHoldsNoQuit()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        _ = MacQuit.TakeAsked();

        Assert.Equal(0u, (uint)MacQuit.Answering(held: true));
        Assert.False(MacQuit.Waiting);
        Assert.True(MacQuit.TakeAsked());
        Assert.False(MacQuit.TakeAsked());

        Assert.Equal(2u, (uint)MacQuit.Answering(held: false));
        Assert.True(MacQuit.Waiting);
        Assert.True(MacQuit.TakeAsked());
    }
}
