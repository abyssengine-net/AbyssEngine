using System.Diagnostics;

namespace Abyss.Editor.App.Tests;

/// <summary>
/// A tool the editor runs to build a game's executable (<see cref="GameProject.Run"/>): run to its
/// end and read, or stopped with everything it started, as closing the editor stops it.
/// </summary>
public sealed class ToolRunTests
{
    /// <summary>A shell that starts a child which waits a minute, the child's own process named <paramref name="child"/>.</summary>
    private static ProcessStartInfo Waiting(out string child)
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        if (OperatingSystem.IsWindows())
        {
            child = "PING";
            start.ArgumentList.Add("/c");
            start.ArgumentList.Add("ping -n 60 127.0.0.1 > nul & echo done");
        }
        else
        {
            // Two commands, so the shell waits for its child rather than becoming it.
            child = "sleep";
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add("sleep 60; echo done");
        }

        return start;
    }

    /// <summary>A tool run to its end says its exit code and both its outputs.</summary>
    [Fact]
    public void AToolRunToItsEndIsRead()
    {
        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
        start.ArgumentList.Add(OperatingSystem.IsWindows() ? "echo said& echo wrong 1>&2& exit 3" : "echo said; echo wrong 1>&2; exit 3");

        GameProject.Ran ran = GameProject.Run(start, CancellationToken.None, "not started");

        Assert.Equal((3, "said", "wrong", false), (ran.ExitCode, ran.Output.Trim(), ran.Errors.Trim(), ran.Stopped));
    }

    /// <summary>
    /// Stopped, a tool ends with every process it started, so that nothing goes on after it and
    /// nothing holds its outputs open; and it says it was stopped.
    /// </summary>
    [Fact]
    public async Task AToolStoppedEndsWithWhatItStarted()
    {
        ProcessStartInfo start = Waiting(out string child);
        HashSet<int> before = [.. Process.GetProcessesByName(child).Select(process => process.Id)];
        using var stop = new CancellationTokenSource();
        var clock = Stopwatch.StartNew();
        Task<GameProject.Ran> running = Task.Run(() => GameProject.Run(start, stop.Token, "not started"));

        Process? started = null;
        while (started is null && clock.Elapsed < TimeSpan.FromSeconds(20))
        {
            started = Process.GetProcessesByName(child).FirstOrDefault(process => !before.Contains(process.Id));
            await Task.Delay(20);
        }

        Assert.NotNull(started);
        stop.Cancel();

        // Waiting for what it started, it would not end for a minute.
        GameProject.Ran ran = await running.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(ran.Stopped);
        Assert.DoesNotContain("done", ran.Output, StringComparison.Ordinal);
        Assert.True(started.WaitForExit(TimeSpan.FromSeconds(5)), "what it started is still running");
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(50));
    }

    /// <summary>A tool that cannot be started says so as it is told to, and why.</summary>
    [Fact]
    public void AToolThatCannotStartIsRefused()
    {
        var start = new ProcessStartInfo(Path.Combine(Path.GetTempPath(), $"abyss-no-tool-{Guid.NewGuid():N}.exe"))
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        GameProjectException refused = Assert.Throws<GameProjectException>(() => GameProject.Run(start, CancellationToken.None, "The tool could not be started."));
        // What the platform said after it, in brackets.
        Assert.StartsWith("The tool could not be started. (", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(")", refused.Message, StringComparison.Ordinal);
    }
}
