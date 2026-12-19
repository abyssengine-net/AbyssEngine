namespace Abyss.Editor.App.Tests;

/// <summary>
/// Work handed to a dispatch queue and waited for, as a file dialog is handed to macOS's main thread. The main
/// queue itself is not used: xunit runs no test on the main thread, which drains it, so a test waiting on it would
/// wait forever; a queue of the test's own goes through the same call.
/// </summary>
public sealed class MainQueueTests
{
    /// <summary>What the work answers comes back to the thread that waited for it, and what it throws is thrown there.</summary>
    [Fact]
    public void WorkOnAQueueGivesBackItsAnswerAndWhatItThrows()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        nint queue = MainQueue.NewQueue("net.abyssengine.tests.mainqueue");
        try
        {
            Assert.Equal("chosen.abypackage", MainQueue.Run(queue, () => "chosen.abypackage"));
            Assert.Null(MainQueue.Run<string?>(queue, () => null));

            var refused = Assert.Throws<InvalidOperationException>(() => MainQueue.Run<int>(queue, () => throw new InvalidOperationException("no panel")));
            Assert.Equal("no panel", refused.Message);
            Assert.Contains(nameof(WorkOnAQueueGivesBackItsAnswerAndWhatItThrows), refused.StackTrace);
        }
        finally
        {
            MainQueue.Release(queue);
        }
    }
}
