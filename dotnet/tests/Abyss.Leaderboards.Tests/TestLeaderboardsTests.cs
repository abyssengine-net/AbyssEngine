using Abyss.Core;

namespace Abyss.Leaderboards.Tests;

/// <summary>
/// The editor's Test Leaderboards: the player's best kept in the project's cache and outliving it, forgotten with
/// Reset and Reset All, a file it can't read, its made-up rivals ranked with the player for each scope, scores
/// written as their format counts, and its window showing each best and resetting it.
/// </summary>
[Collection(LeaderboardsLog.Name)]
public sealed class TestLeaderboardsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-test-leaderboards-{Guid.NewGuid():N}");
    private readonly LeaderboardDefinition _highScore = new() { Name = "HighScore", Id = "High Score" };
    private readonly LeaderboardDefinition _bestTime = new() { Name = "BestTime", Id = "Best Time", Order = LeaderboardOrder.LowerIsBetter, Format = LeaderboardFormat.Milliseconds };
    private readonly LeaderboardsSettings _settings = new();

    public TestLeaderboardsTests() =>
        _settings.Leaderboards = [_highScore, _bestTime, new() { Name = "Unnamed", Id = string.Empty }];

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string File => Path.Combine(_folder, "cache", TestLeaderboards.FileName);

    /// <summary>
    /// The player's best, said in the log as it is beaten, is kept in the project's cache, so the next Play finds it
    /// as a real service's is found; a score no better changes nothing.
    /// </summary>
    [Fact]
    public void TheBestOutlivesIt()
    {
        TestLeaderboards test = Made();
        LogReader log = LogReader.FromNow();
        Assert.False(test.Keeps);
        test.Submit(_bestTime, 83456);
        test.Submit(_bestTime, 90000);
        test.Submit(_highScore, 12500);
        Assert.Equal(["Leaderboards.BestTime has a new best, 1:23.456", "Leaderboards.HighScore has a new best, 12500"], LeaderboardsLog.Said(log, LogSeverity.Info));
        Assert.True(System.IO.File.Exists(File));

        TestLeaderboards next = Made();
        Assert.True(next.Keeps);
        Assert.Equal(83456, next.BestOf(_bestTime));
        Assert.Equal(12500, next.BestOf(_highScore));
    }

    /// <summary>Reset forgets one leaderboard's best, as if the player never played it; Reset All forgets them all, in the file too.</summary>
    [Fact]
    public void ResetAndResetAllForget()
    {
        TestLeaderboards test = Made();
        test.Submit(_bestTime, 83456);
        test.Submit(_highScore, 12500);

        test.Reset(_bestTime);
        Assert.Null(test.BestOf(_bestTime));
        Assert.Equal(12500, test.BestOf(_highScore));
        test.Submit(_bestTime, 99000);
        Assert.Equal(99000, test.BestOf(_bestTime));

        test.Forget();
        Assert.False(test.Keeps);
        Assert.False(Made().Keeps);
    }

    /// <summary>A file it can't read is said, and it starts with nothing kept, writing a good file at the next change.</summary>
    [Fact]
    public void AFileItCantReadStartsItWithNone()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, "{ not json");
        LogReader log = LogReader.FromNow();

        TestLeaderboards test = Made();
        Assert.Null(test.BestOf(_highScore));
        Assert.Single(LeaderboardsLog.Said(log, LogSeverity.Warning), said => said.StartsWith($"Test Leaderboards could not be read from {File}, so it starts with none: ", StringComparison.Ordinal));

        test.Submit(_highScore, 12500);
        Assert.Equal(12500, Made().BestOf(_highScore));
    }

    /// <summary>With no project open it keeps what it is told while it lives, and writes nothing.</summary>
    [Fact]
    public void WithNoProjectItKeepsWhatItIsToldWhileItLives()
    {
        var test = new TestLeaderboards(() => null, () => _settings);
        test.Submit(_highScore, 12500);
        Assert.Equal(12500, test.BestOf(_highScore));
        Assert.False(Directory.Exists(_folder));
    }

    /// <summary>
    /// Before the player has a score, the top is made-up rivals, Rival 1 down, best first; once they have one, the
    /// rivals spread around it, from half of it to half as much again, and the player ranks among them, the same
    /// each time it is loaded.
    /// </summary>
    [Fact]
    public async Task TheTopIsRivalsAroundThePlayer()
    {
        TestLeaderboards test = Made();
        LeaderboardResult before = await test.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Null(before.Failure);
        Assert.Null(before.Player);
        Assert.Equal(TestLeaderboards.Rivals, before.Total);
        Assert.Equal(Enumerable.Range(1, 10), before.Entries.Select(entry => entry.Rank));
        Assert.Equal(Enumerable.Range(1, 10).Select(rank => $"Rival {rank}"), before.Entries.Select(entry => entry.Name));
        Assert.Equal(before.Entries.Select(entry => entry.Score).OrderDescending(), before.Entries.Select(entry => entry.Score));

        test.Submit(_highScore, 5000);
        LeaderboardResult after = await test.Load(_highScore, LeaderboardScope.Top, PlayerLeaderboards.MostEntries, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(TestLeaderboards.Rivals + 1, after.Total);
        Assert.Equal(TestLeaderboards.Rivals + 1, after.Entries.Count);
        Assert.Equal(Enumerable.Range(1, TestLeaderboards.Rivals + 1), after.Entries.Select(entry => entry.Rank));
        Assert.Equal(after.Entries.Select(entry => entry.Score).OrderDescending(), after.Entries.Select(entry => entry.Score));
        Assert.All(after.Entries.Where(entry => !entry.IsPlayer), rival => Assert.InRange(rival.Score, 2500, 7500));
        LeaderboardEntry player = Assert.Single(after.Entries, entry => entry.IsPlayer);
        Assert.Equal(new LeaderboardEntry(player.Rank, TestLeaderboards.PlayerName, 5000, IsPlayer: true), player);
        Assert.Equal(player, after.Player);
        Assert.InRange(player.Rank, 6, 16);

        LeaderboardResult again = await test.Load(_highScore, LeaderboardScope.Top, PlayerLeaderboards.MostEntries, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(after.Entries, again.Entries);
    }

    /// <summary>
    /// The rivals stay where the player's first score put them, so the player climbs as they improve, to the top;
    /// once the leaderboard is reset they are made again around the next.
    /// </summary>
    [Fact]
    public async Task ThePlayerClimbsTheRivals()
    {
        TestLeaderboards test = Made();
        test.Submit(_highScore, 5000);
        test.Submit(_highScore, 8000);
        LeaderboardResult top = await test.Load(_highScore, LeaderboardScope.Top, 3, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3], top.Entries.Select(entry => entry.Rank));
        Assert.True(top.Entries[0].IsPlayer);
        Assert.Equal(1, top.Player?.Rank);

        test.Reset(_highScore);
        test.Submit(_highScore, 100_000);
        LeaderboardResult reset = await test.Load(_highScore, LeaderboardScope.Top, PlayerLeaderboards.MostEntries, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.All(reset.Entries.Where(entry => !entry.IsPlayer), rival => Assert.InRange(rival.Score, 50_000, 150_000));
    }

    /// <summary>
    /// Around the player, the player is in the middle, but where that runs past either end; with no score yet, the
    /// top is loaded instead.
    /// </summary>
    [Fact]
    public async Task AroundThePlayerHasThePlayerInTheMiddle()
    {
        TestLeaderboards test = Made();
        LeaderboardResult none = await test.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], none.Entries.Select(entry => entry.Rank));
        Assert.Null(none.Player);

        test.Submit(_highScore, 5000);
        LeaderboardResult around = await test.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(5, around.Entries.Count);
        Assert.True(around.Entries[2].IsPlayer);
        Assert.Equal(around.Player, around.Entries[2]);
        Assert.Equal(Enumerable.Range(around.Entries[0].Rank, 5), around.Entries.Select(entry => entry.Rank));

        test.Submit(_highScore, 1_000_000);
        LeaderboardResult first = await test.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], first.Entries.Select(entry => entry.Rank));
        Assert.True(first.Entries[0].IsPlayer);
    }

    /// <summary>The friends are every fourth rival, from Rival 3, and the player, ranked among themselves.</summary>
    [Fact]
    public async Task FriendsAreRankedAmongThemselves()
    {
        TestLeaderboards test = Made();
        test.Submit(_highScore, 5000);
        LeaderboardResult friends = await test.Load(_highScore, LeaderboardScope.Friends, PlayerLeaderboards.MostEntries, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(6, friends.Total);
        Assert.Equal([1, 2, 3, 4, 5, 6], friends.Entries.Select(entry => entry.Rank));
        Assert.Equal(
            ["Rival 11", "Rival 15", "Rival 19", "Rival 3", "Rival 7", TestLeaderboards.PlayerName],
            friends.Entries.Select(entry => entry.Name).Order(StringComparer.Ordinal));
        Assert.Equal(friends.Entries.Select(entry => entry.Score).OrderDescending(), friends.Entries.Select(entry => entry.Score));
        Assert.Equal(friends.Player, Assert.Single(friends.Entries, entry => entry.IsPlayer));

        LeaderboardResult two = await test.Load(_highScore, LeaderboardScope.Friends, 2, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2], two.Entries.Select(entry => entry.Rank));
    }

    /// <summary>Where lower is better, the lowest score ranks first; a time's rivals are spread around the player's too.</summary>
    [Fact]
    public async Task WhereLowerIsBetterTheLowestRanksFirst()
    {
        TestLeaderboards test = Made();
        test.Submit(_bestTime, 60_000);
        test.Submit(_bestTime, 40_000);
        LeaderboardResult top = await test.Load(_bestTime, LeaderboardScope.Top, PlayerLeaderboards.MostEntries, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(top.Entries.Select(entry => entry.Score).Order(), top.Entries.Select(entry => entry.Score));
        Assert.Equal(40_000, top.Player?.Score);
        Assert.All(top.Entries.Where(entry => !entry.IsPlayer), rival => Assert.InRange(rival.Score, 30_000, 90_000));
    }

    /// <summary>A score is written as its leaderboard's format counts it: a number, a clock of seconds, or of milliseconds.</summary>
    [Fact]
    public void ScoresAreWrittenAsTheirFormatCounts()
    {
        Assert.Equal("12500", TestLeaderboards.Written(LeaderboardFormat.Number, 12500));
        Assert.Equal("-40", TestLeaderboards.Written(LeaderboardFormat.Number, -40));
        Assert.Equal("0:07", TestLeaderboards.Written(LeaderboardFormat.Seconds, 7));
        Assert.Equal("1:23", TestLeaderboards.Written(LeaderboardFormat.Seconds, 83));
        Assert.Equal("1:02:03", TestLeaderboards.Written(LeaderboardFormat.Seconds, 3723));
        Assert.Equal("1:23.456", TestLeaderboards.Written(LeaderboardFormat.Milliseconds, 83456));
        Assert.Equal("1:02:03.004", TestLeaderboards.Written(LeaderboardFormat.Milliseconds, 3_723_004));
        Assert.Equal("-1:23.456", TestLeaderboards.Written(LeaderboardFormat.Milliseconds, -83456));
        Assert.Equal("-2562047788015215:30:08", TestLeaderboards.Written(LeaderboardFormat.Seconds, long.MinValue));
    }

    /// <summary>
    /// The window shows each leaderboard that has an ID with the player's best on it; Reset forgets one, and Reset
    /// All, there once anything is kept, forgets them all.
    /// </summary>
    [Fact]
    public void TheWindowShowsEachBestAndResetsIt()
    {
        TestLeaderboards test = Made();
        Assert.Equal(["row HighScore##High Score", "row BestTime##Best Time"], Drawn(test));

        test.Submit(_highScore, 12500);
        test.Submit(_bestTime, 83456);
        Assert.Equal(
            [
                "row HighScore 12500##High Score", "button Reset##High Score",
                "row BestTime 1:23.456##Best Time", "button Reset##Best Time",
                "separator", "button Reset All",
            ],
            Drawn(test));

        Drawn(test, "Reset##High Score");
        Assert.Null(test.BestOf(_highScore));
        Assert.Equal(83456, test.BestOf(_bestTime));

        Drawn(test, "Reset All");
        Assert.False(test.Keeps);
        Assert.Equal(["row HighScore##High Score", "row BestTime##Best Time"], Drawn(test));
    }

    private TestLeaderboards Made() => new(() => File, () => _settings);

    private static List<string> Drawn(TestLeaderboards test, string? pressed = null)
    {
        var ui = new Pressing(pressed);
        TestLeaderboardsWindow.Draw(ui, test);
        return ui.Said;
    }
}
