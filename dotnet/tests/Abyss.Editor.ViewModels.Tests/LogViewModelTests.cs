using Abyss.Core;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The Logs panel, as a model: what it shows, what it counts, and what it lets go of.
/// </summary>
public sealed class LogViewModelTests
{
    private static long _sequence;

    private static LogEntry Said(LogSeverity severity, string message, string source = "game") =>
        new(Interlocked.Increment(ref _sequence), severity, DateTimeOffset.UtcNow, source, message);

    private static List<string> Shown(LogViewModel logs) => [.. logs.Shown.Select(line => line.Headline)];

    /// <summary>Everything is shown in the order it was said, and each severity is counted.</summary>
    [Fact]
    public void EverythingIsShownInOrderAndCounted()
    {
        var logs = new LogViewModel();

        logs.Add([
            Said(LogSeverity.Info, "a"),
            Said(LogSeverity.Warning, "b"),
            Said(LogSeverity.Error, "c"),
            Said(LogSeverity.Warning, "d"),
        ]);

        Assert.Equal(["a", "b", "c", "d"], Shown(logs));
        Assert.Equal((1, 2, 1), (logs.InfoCount, logs.WarningCount, logs.ErrorCount));
    }

    /// <summary>
    /// A filter hides a severity and its count stays, so a hidden error still says it is there.
    /// </summary>
    /// <remarks>
    /// What arrives while a severity is hidden is counted too, and appears in its place when the
    /// filter is turned back on - not at the end, where it would look newer than it is.
    /// </remarks>
    [Fact]
    public void AFilterHidesASeverityAndItsCountStays()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "a"), Said(LogSeverity.Warning, "b")]);

        logs.ShowWarnings = false;
        logs.Add([Said(LogSeverity.Warning, "c"), Said(LogSeverity.Info, "d")]);

        Assert.Equal(["a", "d"], Shown(logs));
        Assert.Equal(2, logs.WarningCount);

        logs.ShowWarnings = true;

        Assert.Equal(["a", "b", "c", "d"], Shown(logs));
    }

    /// <summary>All three filters are independent, and with all of them off nothing is shown.</summary>
    [Fact]
    public void EachFilterIsItsOwn()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "a"), Said(LogSeverity.Warning, "b"), Said(LogSeverity.Error, "c")]);

        logs.ShowInfo = false;
        Assert.Equal(["b", "c"], Shown(logs));

        logs.ShowErrors = false;
        Assert.Equal(["b"], Shown(logs));

        logs.ShowWarnings = false;
        Assert.Empty(logs.Shown);
        Assert.Equal(3, logs.Count);
        Assert.False(logs.Shows(LogSeverity.Info) || logs.Shows(LogSeverity.Warning) || logs.Shows(LogSeverity.Error));
    }

    /// <summary>Clear empties the panel and its counts, and leaves the filters as they were.</summary>
    [Fact]
    public void ClearEmptiesThePanelAndKeepsTheFilters()
    {
        var logs = new LogViewModel(2);
        logs.ShowInfo = false;
        logs.Add([Said(LogSeverity.Error, "a"), Said(LogSeverity.Error, "b"), Said(LogSeverity.Error, "c")]);

        logs.Clear.Execute(null);

        Assert.Empty(logs.Shown);
        Assert.Equal((0, 0, 0, 0L), (logs.InfoCount, logs.WarningCount, logs.ErrorCount, logs.Dropped));
        Assert.False(logs.ShowInfo);
    }

    /// <summary>
    /// Past its capacity the panel lets go of the oldest, keeps its counts true, and says how many.
    /// </summary>
    [Fact]
    public void PastItsCapacityTheOldestGoAndItSaysHowMany()
    {
        var logs = new LogViewModel(3);
        logs.ShowWarnings = false;

        logs.Add([Said(LogSeverity.Warning, "a"), Said(LogSeverity.Info, "b"), Said(LogSeverity.Error, "c")]);
        logs.Add([Said(LogSeverity.Info, "d"), Said(LogSeverity.Info, "e")]);

        Assert.Equal(3, logs.Count);
        Assert.Equal(2, logs.Dropped);
        Assert.Equal(["c", "d", "e"], Shown(logs));
        Assert.Equal((2, 0, 1), (logs.InfoCount, logs.WarningCount, logs.ErrorCount));

        logs.ShowWarnings = true;
        Assert.Equal(["c", "d", "e"], Shown(logs));
    }

    /// <summary>
    /// A row shows the first line and counts the rest; the details have all of it, and the moment
    /// to the millisecond.
    /// </summary>
    [Fact]
    public void ARowShowsTheFirstLineAndTheDetailsAllOfIt()
    {
        var logs = new LogViewModel();
        string trace = "boom\r\n" + string.Join('\n', Enumerable.Range(0, 40).Select(line => $"  at F{line}()"));

        logs.Add([Said(LogSeverity.Error, trace), Said(LogSeverity.Info, "one line")]);

        LogLineViewModel error = logs.Shown[0];
        Assert.Equal("boom", error.Headline);
        Assert.Equal(40, error.MoreLines);
        Assert.Equal("+40 lines", error.More);
        Assert.Equal(trace, error.Message);
        Assert.Matches(@"^\d\d:\d\d:\d\d$", error.Time);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3}$", error.Stamp);
        Assert.EndsWith(error.Time, error.Stamp[..^4], StringComparison.Ordinal);

        LogLineViewModel info = logs.Shown[1];
        Assert.Equal((0, string.Empty, "one line"), (info.MoreLines, info.More, info.Message));
    }

    /// <summary>
    /// A click on a line picks it, a click on another picks that one instead, and a click on the
    /// picked one lets go of it.
    /// </summary>
    [Fact]
    public void AClickPicksALineAndASecondClickLetsGo()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "a"), Said(LogSeverity.Error, "b")]);

        logs.Click(logs.Shown[0]);
        Assert.Same(logs.Shown[0], logs.Selected);
        Assert.Equal(0, logs.SelectedIndex);

        logs.Click(logs.Shown[1]);
        Assert.Same(logs.Shown[1], logs.Selected);

        logs.Click(logs.Shown[1]);
        Assert.Null(logs.Selected);
        Assert.Equal(-1, logs.SelectedIndex);

        logs.Click(logs.Shown[0]);
        logs.Deselect();
        Assert.Null(logs.Selected);
    }

    /// <summary>The arrow keys move the pick from line to line and stop at either end.</summary>
    [Fact]
    public void TheArrowsMoveThePickAndStopAtTheEnds()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "a"), Said(LogSeverity.Warning, "b"), Said(LogSeverity.Error, "c")]);

        // Nothing picked, nothing to move.
        Assert.False(logs.Step(1));
        Assert.Null(logs.Selected);

        logs.Click(logs.Shown[1]);
        Assert.True(logs.Step(1));
        Assert.Equal("c", logs.Selected?.Headline);
        Assert.False(logs.Step(1));
        Assert.Equal("c", logs.Selected?.Headline);

        Assert.True(logs.Step(-5));
        Assert.Equal("a", logs.Selected?.Headline);

        // The arrows go through what is shown, so a hidden line is stepped over.
        logs.ShowWarnings = false;
        Assert.True(logs.Step(1));
        Assert.Equal("c", logs.Selected?.Headline);
    }

    /// <summary>
    /// A picked line that leaves the list is let go of: hidden by its filter, cleared, or the oldest
    /// past the capacity. A filter for something else leaves it picked.
    /// </summary>
    /// <remarks>
    /// Details of a line nobody can see on the list would be details of nothing that is there, and
    /// the arrows would have nowhere to go from it.
    /// </remarks>
    [Fact]
    public void APickedLineThatLeavesTheListIsLetGo()
    {
        var logs = new LogViewModel(3);
        logs.Add([Said(LogSeverity.Warning, "a"), Said(LogSeverity.Info, "b")]);

        logs.Click(logs.Shown[0]);
        logs.ShowInfo = false;
        Assert.Equal("a", logs.Selected?.Headline);

        logs.ShowWarnings = false;
        Assert.Null(logs.Selected);

        logs.ShowWarnings = true;
        logs.ShowInfo = true;
        logs.Click(logs.Shown[0]);
        logs.Add([Said(LogSeverity.Info, "c")]);
        Assert.Equal("a", logs.Selected?.Headline);

        logs.Add([Said(LogSeverity.Info, "d")]);
        Assert.Null(logs.Selected);

        logs.Click(logs.Shown[^1]);
        logs.Clear.Execute(null);
        Assert.Null(logs.Selected);
    }

    /// <summary>Only a line on the list can be picked.</summary>
    [Fact]
    public void OnlyALineOnTheListCanBePicked()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "a"), Said(LogSeverity.Error, "b")]);

        LogLineViewModel hidden = logs.Shown[0];
        logs.ShowInfo = false;

        Assert.Throws<ArgumentException>(() => logs.Selected = hidden);
        Assert.Null(logs.Selected);
    }

    /// <summary>
    /// Pulling reads the engine's log, from where the reader is, into the panel.
    /// </summary>
    /// <remarks>
    /// Through the real log, so what reaches the panel is what the engine said - including a
    /// message from the editor, under the name it was written with.
    /// </remarks>
    [Fact]
    public void PullingReadsTheEnginesLog()
    {
        var logs = new LogViewModel();
        LogReader reader = LogReader.FromNow();
        string marker = Guid.NewGuid().ToString("N");

        Log.Write(LogSeverity.Warning, "editor", $"saved nothing {marker}");

        Assert.True(logs.Pull(reader) >= 1);
        LogLineViewModel line = Assert.Single(logs.Shown, line => line.Headline.Contains(marker, StringComparison.Ordinal));
        Assert.Equal((LogSeverity.Warning, "editor"), (line.Severity, line.Source));

        // Pulled again, what was read is not read twice.
        logs.Pull(reader);
        Assert.Single(logs.Shown, line => line.Headline.Contains(marker, StringComparison.Ordinal));
    }

    /// <summary>
    /// The search keeps the lines that say it or whose source is it, ignoring case, new ones too; a
    /// picked line it hides is let go of, and an empty search shows everything again.
    /// </summary>
    [Fact]
    public void TheSearchKeepsTheLinesThatSayIt()
    {
        var logs = new LogViewModel();
        logs.Add([Said(LogSeverity.Info, "Loaded level one"), Said(LogSeverity.Warning, "slow frame", "render"), Said(LogSeverity.Info, "Saved")]);
        logs.Selected = logs.Shown[2];

        logs.Search = "LEVEL";
        Assert.Equal(["Loaded level one"], Shown(logs));
        Assert.Null(logs.Selected);

        logs.Search = "render";
        logs.Add([Said(LogSeverity.Error, "render lost its device"), Said(LogSeverity.Info, "quiet")]);
        Assert.Equal(["slow frame", "render lost its device"], Shown(logs));

        logs.ShowErrors = false;
        Assert.Equal(["slow frame"], Shown(logs));

        logs.ShowErrors = true;
        logs.Search = string.Empty;
        Assert.Equal(5, logs.Shown.Count);
    }

    /// <summary>
    /// Collapsed, a message said again is one line at the first one's place, which counts them; one
    /// differing in its severity or its source is a line of its own; and as the oldest go past the
    /// capacity, a message is counted down and goes once none of it is left.
    /// </summary>
    [Fact]
    public void CollapsedAMessageSaidAgainIsOneLineThatCountsThem()
    {
        var logs = new LogViewModel(capacity: 6);
        logs.Add([Said(LogSeverity.Warning, "spin"), Said(LogSeverity.Info, "a"), Said(LogSeverity.Warning, "spin"), Said(LogSeverity.Error, "spin")]);

        logs.Collapse = true;
        Assert.Equal(["spin", "a", "spin"], Shown(logs));
        Assert.Equal([2, 1, 1], logs.Shown.Select(logs.Repeats));

        logs.Add([Said(LogSeverity.Warning, "spin"), Said(LogSeverity.Warning, "spin", "other")]);
        Assert.Equal([3, 1, 1, 1], logs.Shown.Select(logs.Repeats));
        Assert.Equal(["spin", "a", "spin", "spin"], Shown(logs));

        // Past the capacity of six: the first spin and then a go, the first spin's line staying for the two left.
        logs.Add([Said(LogSeverity.Info, "b")]);
        Assert.Equal(["spin", "a", "spin", "spin", "b"], Shown(logs));
        Assert.Equal(2, logs.Repeats(logs.Shown[0]));
        logs.Add([Said(LogSeverity.Info, "c")]);
        Assert.Equal(["spin", "spin", "spin", "b", "c"], Shown(logs));

        logs.Collapse = false;
        Assert.Equal(6, logs.Shown.Count);
        Assert.All(logs.Shown, line => Assert.Equal(1, logs.Repeats(line)));
    }

    /// <summary>
    /// A line names the files a .NET stack trace, a compiler's error and Rust's name, where they are
    /// here: the game's first, each once, by its path under the game's folder, and a double click's
    /// Open asks for the first at its line.
    /// </summary>
    [Fact]
    public void ALineNamesTheFilesItsTraceAndErrorsName()
    {
        string home = Path.Combine(Path.GetTempPath(), $"abyss-log-locations-{Guid.NewGuid():N}");
        string scripts = Path.Combine(home, "scripts", "My Things");
        Directory.CreateDirectory(scripts);
        Directory.CreateDirectory(Path.Combine(home, "rust", "src"));
        string wobble = Path.Combine(scripts, "Wobble.cs");
        File.WriteAllText(wobble, "// wobble");
        File.WriteAllText(Path.Combine(home, "rust", "src", "lib.rs"), "// lib");
        string elsewhere = Path.Combine(Path.GetTempPath(), $"abyss-log-elsewhere-{Guid.NewGuid():N}.cs");
        File.WriteAllText(elsewhere, "// elsewhere");
        try
        {
            var logs = new LogViewModel { Home = () => home };
            logs.Add([Said(LogSeverity.Error, $"""
                System.InvalidOperationException: no
                   at Somewhere.Else() in {elsewhere}:line 3
                   at My.Wobble.Run() in {wobble}:line 42
                   at Gone.Away() in C:\nowhere\Gone.cs:line 9
                scripts/My Things/Wobble.cs(12,5): error CS0103 is not this, its path has a space
                thread 'main' panicked at rust/src/lib.rs:7:9:
                   at My.Wobble.Run() in {wobble}:line 42
                """)]);

            IReadOnlyList<LogLocation> named = logs.LocationsOf(logs.Shown[0]);
            Assert.Equal(
                [("scripts/My Things/Wobble.cs:42", 42), ("rust/src/lib.rs:7", 7), ($"{Path.GetFileName(elsewhere)}:3", 3)],
                named.Select(each => (each.Shown, each.Line)));
            Assert.Equal(Path.GetFullPath(wobble), named[0].Path);

            var asked = new List<(string, int)>();
            logs.OpenRequested += (path, line) => asked.Add((path, line));
            Assert.True(logs.Open(logs.Shown[0]));
            logs.Open(named[1]);
            Assert.Equal([(Path.GetFullPath(wobble), 42), (named[1].Path, 7)], asked);

            logs.Add([Said(LogSeverity.Info, "nothing here")]);
            Assert.False(logs.Open(logs.Shown[1]));
            Assert.Empty(logs.LocationsOf(logs.Shown[1]));
        }
        finally
        {
            Directory.Delete(home, recursive: true);
            File.Delete(elsewhere);
        }
    }
}
