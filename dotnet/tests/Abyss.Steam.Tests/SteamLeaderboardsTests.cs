using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.Steam.Tests;

/// <summary>
/// The game's leaderboards on Steam, against a stand-in for Steam: each found once, made with its Order and Format; scores
/// sent one at a time, ten in ten minutes, a failed one again a minute on; the top, the scores around the player and the
/// friends' loaded with names, ranks and the player's own; and what can't be loaded answered as a failure.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamLeaderboardsTests
{
    private readonly FakeSteam _fake = new();
    private readonly FakeClock _clock = new();
    private readonly SteamSettings _settings = new() { AppId = 480 };
    private readonly LeaderboardDefinition _highScore = new() { Name = "HighScore", Id = "High Score" };
    private readonly LeaderboardDefinition _bestTime = new() { Name = "BestTime", Id = "Best Time", Order = LeaderboardOrder.LowerIsBetter, Format = LeaderboardFormat.Milliseconds };

    /// <summary>
    /// A score is sent once its leaderboard is found, made where the app has none with its Order and Format as Steam's sort and
    /// display; one leaderboard's score at a time; of the scores waiting for a leaderboard, only the best; and one Steam keeps a
    /// better score than, sent without a word.
    /// </summary>
    [Fact]
    public void AScoreIsSentToItsLeaderboardFoundOrMade()
    {
        Steam steam = Connected();
        LogReader log = LogReader.FromNow();
        steam.Leaderboards.Submit(_highScore, 100);
        steam.Leaderboards.Submit(_bestTime, 9000);
        steam.Leaderboards.Submit(_bestTime, 9500);
        steam.Leaderboards.Submit(_bestTime, 8000);
        Frames(steam, 8);

        Assert.Equal(
            [
                $"find High Score {SteamLeaderboardSort.Descending} {SteamLeaderboardDisplay.Numeric}", "upload High Score 100",
                $"find Best Time {SteamLeaderboardSort.Ascending} {SteamLeaderboardDisplay.Milliseconds}", "upload Best Time 8000",
            ],
            _fake.Calls);
        Assert.Equal(["Leaderboards.HighScore has the player's 100 on Steam, ranked 1", "Leaderboards.BestTime has the player's 8000 on Steam, ranked 1"], SteamLog.Said(log, LogSeverity.Info));

        steam.Leaderboards.Submit(_highScore, 50);
        Frames(steam, 4);
        Assert.Equal("upload High Score 50", _fake.Calls[^1]);
        Assert.Single(_fake.Calls, call => call.StartsWith("find High Score", StringComparison.Ordinal));
        Assert.Empty(SteamLog.Said(log, LogSeverity.Info));
    }

    /// <summary>Steam takes ten scores in ten minutes: an eleventh waits until the first of the ten is ten minutes old.</summary>
    [Fact]
    public void TenScoresAreSentInTenMinutesAndTheNextWaits()
    {
        Steam steam = Connected();
        for (int score = 1; score <= SteamLeaderboards.UploadsAllowed + 1; score++)
        {
            steam.Leaderboards.Submit(_highScore, score);
            Frames(steam, 4);
            _clock.Advance(TimeSpan.FromSeconds(10));
        }

        Assert.Equal(SteamLeaderboards.UploadsAllowed, Uploads());

        _clock.Now = SteamLeaderboards.UploadWindow - TimeSpan.FromSeconds(1);
        Frames(steam, 4);
        Assert.Equal(SteamLeaderboards.UploadsAllowed, Uploads());

        _clock.Now = SteamLeaderboards.UploadWindow;
        Frames(steam, 4);
        Assert.Equal(SteamLeaderboards.UploadsAllowed + 1, Uploads());
        Assert.Equal("upload High Score 11", _fake.Calls[^1]);
    }

    /// <summary>A score Steam did not keep is said once, and sent again a minute on, not before.</summary>
    [Fact]
    public void AScoreSteamDidNotKeepIsSentAgainAMinuteOn()
    {
        Steam steam = Connected();
        _fake.UploadsFail = true;
        LogReader log = LogReader.FromNow();
        steam.Leaderboards.Submit(_highScore, 100);
        Frames(steam, 6);
        Assert.Equal(1, Uploads());
        Assert.Equal(["Steam did not keep Leaderboards.HighScore's score 100, so it is sent again in a minute"], SteamLog.Said(log, LogSeverity.Warning));

        _clock.Advance(SteamLeaderboards.RetryAfter - TimeSpan.FromSeconds(1));
        Frames(steam, 4);
        Assert.Equal(1, Uploads());

        _fake.UploadsFail = false;
        _clock.Advance(TimeSpan.FromSeconds(1));
        Frames(steam, 4);
        Assert.Equal(2, Uploads());
        Assert.Equal(100, _fake.Leaderboards["High Score"].Ranked().Single().Score);
        Assert.Empty(SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>A score outside the 32 bits Steam keeps is said, and not sent.</summary>
    [Fact]
    public void AScoreSteamCantHoldIsNotSent()
    {
        Steam steam = Connected();
        LogReader log = LogReader.FromNow();
        steam.Leaderboards.Submit(_highScore, 3_000_000_000);
        steam.Leaderboards.Submit(_highScore, -3_000_000_000);
        Frames(steam, 4);

        Assert.Empty(_fake.Calls);
        Assert.Equal(
            [
                "Steam keeps scores from -2147483648 to 2147483647, so Leaderboards.HighScore's 3000000000 was not sent",
                "Steam keeps scores from -2147483648 to 2147483647, so Leaderboards.HighScore's -3000000000 was not sent",
            ],
            SteamLog.Said(log, LogSeverity.Error));
    }

    /// <summary>A score still waiting as the game stops, for Steam's limit or for Steam itself, is said, as it is never sent.</summary>
    [Fact]
    public void AScoreWaitingAsTheGameStopsIsSaid()
    {
        Steam steam = Connected();
        for (int score = 1; score <= SteamLeaderboards.UploadsAllowed + 1; score++)
        {
            steam.Leaderboards.Submit(_highScore, score);
            Frames(steam, 4);
        }

        LogReader log = LogReader.FromNow();
        steam.Stop();
        Assert.Equal(["Leaderboards.HighScore's best, 11, was not sent before the game stopped, as Steam takes 10 scores in 10 minutes"], SteamLog.Said(log, LogSeverity.Warning));

        Steam lost = Connected();
        _fake.Posted.Enqueue(new SteamEvent.Closing());
        Frames(lost, 1);
        _ = SteamLog.Said(log, LogSeverity.Warning);
        lost.Leaderboards.Submit(_bestTime, 9000);
        Frames(lost, 4);
        lost.Stop();
        Assert.Equal(["Leaderboards.BestTime's best, 9000, was not sent before the game stopped, as the game was no longer connected to Steam"], SteamLog.Said(log, LogSeverity.Warning));

        Steam finding = Connected();
        _fake.Answering = false;
        finding.Leaderboards.Submit(_highScore, 100);
        Frames(finding, 4);
        finding.Stop();
        Assert.Equal(["Leaderboards.HighScore's best, 100, was not sent before the game stopped, as Steam had not found leaderboard High Score yet"], SteamLog.Said(log, LogSeverity.Warning));

        Steam busy = Connected();
        busy.Leaderboards.Submit(_highScore, 100);
        Frames(busy, 4);
        busy.Leaderboards.Submit(_highScore, 200);
        busy.Stop();
        Assert.Equal(["Leaderboards.HighScore's best, 200, was not sent before the game stopped, as Steam takes one score at a time"], SteamLog.Said(log, LogSeverity.Warning));

        // One Steam has, unanswered as the game stops, was sent.
        Steam handed = Connected();
        _fake.Answering = true;
        handed.Leaderboards.Submit(_highScore, 500);
        for (int frame = 0; frame < 10 && !_fake.Calls.Contains("upload High Score 500"); frame++)
        {
            handed.Step();
        }

        Assert.Contains("upload High Score 500", _fake.Calls);
        _fake.Answering = false;
        handed.Stop();
        Assert.Empty(SteamLog.Said(log, LogSeverity.Warning));

        Steam refused = Connected();
        _fake.Answering = true;
        _fake.UploadsFail = true;
        refused.Leaderboards.Submit(_highScore, 300);
        Frames(refused, 6);
        _fake.UploadsFail = false;
        _ = SteamLog.Said(log, LogSeverity.Warning);
        refused.Stop();
        Assert.Equal(["Leaderboards.HighScore's best, 300, was not sent before the game stopped, as Steam did not take the last score sent, and scores wait a minute after that"], SteamLog.Said(log, LogSeverity.Warning));

        Steam late = Connected();
        late.Leaderboards.Submit(_highScore, 400);
        late.Stop();
        Assert.Equal(["Leaderboards.HighScore's best, 400, was not sent before the game stopped"], SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// The top is loaded by rank, with the names Steam knows and those it is asked for, the player's own name, and the player's
    /// own score loaded on its own where it is not among them; the total is how many scores the leaderboard has.
    /// </summary>
    [Fact]
    public async Task TheTopHasNamesRanksAndThePlayersOwn()
    {
        Steam steam = Connected();
        Rivals(30);
        _fake.Leaderboards["High Score"].Keep(FakeSteam.Me, 1550);
        for (int rival = 6; rival <= 10; rival++)
        {
            _fake.Names.Remove(Rival(rival));
            _fake.NamesOnRequest[Rival(rival)] = $"Rival {rival}";
        }

        LeaderboardResult top = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Null(top.Failure);
        Assert.Equal(Enumerable.Range(1, 10).Select(rank => new LeaderboardEntry(rank, $"Rival {rank}", 3100 - (100 * rank), IsPlayer: false)), top.Entries);
        Assert.Equal(new LeaderboardEntry(16, "Gabe", 1550, IsPlayer: true), top.Player);
        Assert.Equal(31, top.Total);
        Assert.Equal(
            [
                $"find High Score {SteamLeaderboardSort.Descending} {SteamLeaderboardDisplay.Numeric}",
                $"download High Score {SteamLeaderboardRequest.Global} 1 10",
                $"download High Score {SteamLeaderboardRequest.AroundUser} 0 0",
                .. Enumerable.Range(6, 5).Select(rival => $"name? {Rival(rival)}"),
            ],
            _fake.Calls);

        LeaderboardResult mine = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 20, CancellationToken.None));
        Assert.Equal(mine.Entries[15], mine.Player);
        Assert.DoesNotContain($"download High Score {SteamLeaderboardRequest.AroundUser} 0 0", _fake.Calls.Skip(8));
    }

    /// <summary>
    /// Around the player are the scores by rank with the player in the middle, but where that runs past either end of the
    /// leaderboard; with no score yet, the top is loaded instead.
    /// </summary>
    [Fact]
    public async Task AroundThePlayerHasThePlayerInTheMiddle()
    {
        Steam steam = Connected();
        Rivals(30);
        LeaderboardResult none = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.AroundPlayer, 5, CancellationToken.None));
        Assert.Equal([1, 2, 3, 4, 5], none.Entries.Select(entry => entry.Rank));
        Assert.Null(none.Player);

        FakeBoard board = _fake.Leaderboards["High Score"];
        board.Keep(FakeSteam.Me, 1550);
        LeaderboardResult middle = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.AroundPlayer, 5, CancellationToken.None));
        Assert.Equal([14, 15, 16, 17, 18], middle.Entries.Select(entry => entry.Rank));
        Assert.Equal(new LeaderboardEntry(16, "Gabe", 1550, IsPlayer: true), middle.Entries[2]);
        Assert.Equal(middle.Entries[2], middle.Player);
        Assert.Equal($"download High Score {SteamLeaderboardRequest.Global} 14 18", _fake.Calls[^1]);

        board.Keep(FakeSteam.Me, 2950);
        LeaderboardResult nearTheTop = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.AroundPlayer, 5, CancellationToken.None));
        Assert.Equal([1, 2, 3, 4, 5], nearTheTop.Entries.Select(entry => entry.Rank));
        Assert.True(nearTheTop.Entries[1].IsPlayer);

        var lowest = new LeaderboardDefinition { Name = "Lowest", Id = "Lowest" };
        Rivals(30, lowest.Id);
        _fake.Leaderboards[lowest.Id].Keep(FakeSteam.Me, 50);
        LeaderboardResult last = await Loaded(steam, steam.Leaderboards.Load(lowest, LeaderboardScope.AroundPlayer, 5, CancellationToken.None));
        Assert.Equal([27, 28, 29, 30, 31], last.Entries.Select(entry => entry.Rank));
        Assert.True(last.Entries[^1].IsPlayer);
    }

    /// <summary>The friends' scores and the player's are ranked among themselves, from 1, the total being how many they are.</summary>
    [Fact]
    public async Task FriendsAreRankedAmongThemselves()
    {
        Steam steam = Connected();
        Rivals(30);
        _fake.Leaderboards["High Score"].Keep(FakeSteam.Me, 1550);
        _fake.Friends.UnionWith([Rival(3), Rival(10), Rival(20)]);

        LeaderboardResult friends = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Friends, 10, CancellationToken.None));
        Assert.Equal(
            [
                new LeaderboardEntry(1, "Rival 3", 2800, IsPlayer: false),
                new LeaderboardEntry(2, "Rival 10", 2100, IsPlayer: false),
                new LeaderboardEntry(3, "Gabe", 1550, IsPlayer: true),
                new LeaderboardEntry(4, "Rival 20", 1100, IsPlayer: false),
            ],
            friends.Entries);
        Assert.Equal(friends.Entries[2], friends.Player);
        Assert.Equal(4, friends.Total);
        Assert.Equal($"download High Score {SteamLeaderboardRequest.Friends} 0 0", _fake.Calls[^1]);

        LeaderboardResult two = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Friends, 2, CancellationToken.None));
        Assert.Equal(["Rival 3", "Rival 10"], two.Entries.Select(entry => entry.Name));
        Assert.Equal(new LeaderboardEntry(3, "Gabe", 1550, IsPlayer: true), two.Player);
    }

    /// <summary>Names Steam doesn't send are waited for three seconds at most; the load then answers with what Steam knows.</summary>
    [Fact]
    public async Task NamesAreWaitedForThreeSecondsAtMost()
    {
        Steam steam = Connected();
        Rivals(3);
        _fake.Names.Remove(Rival(2));
        _fake.NamesOnRequest[Rival(2)] = "Rival 2";
        _fake.NamesArrive = false;

        Task<LeaderboardResult> loading = steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None);
        Frames(steam, 6);
        Assert.False(loading.IsCompleted);

        _clock.Advance(SteamLeaderboards.NameWait - TimeSpan.FromMilliseconds(1));
        Frames(steam, 2);
        Assert.False(loading.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        LeaderboardResult top = await Loaded(steam, loading);
        Assert.Equal(["Rival 1", "[unknown]", "Rival 3"], top.Entries.Select(entry => entry.Name));
    }

    /// <summary>
    /// What can't be loaded is answered as a failure saying why: the game not connected, a leaderboard Steam has none of and
    /// can't make, a call Steam failed or did not take, and Steam closing as a load waits for it.
    /// </summary>
    [Fact]
    public async Task WhatCantBeLoadedIsAnsweredAsAFailure()
    {
        Steam alone = Made();
        LeaderboardResult unconnected = await Loaded(alone, alone.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.NotConnected, "The game is not connected to Steam."), unconnected.Failure);

        Steam steam = Connected();
        _fake.MakesLeaderboards = false;
        LeaderboardResult unknown = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.UnknownLeaderboard, "Steam has no leaderboard named High Score in app 480, and could not make one."), unknown.Failure);
        Assert.Empty(unknown.Entries);

        _fake.MakesLeaderboards = true;
        _fake.CallsFail = true;
        LeaderboardResult failed = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.NotConnected, "Steam could not be reached to find leaderboard High Score."), failed.Failure);
        Assert.True(failed.Failure?.CanRetry);

        _fake.CallsFail = false;
        Assert.Null((await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None))).Failure);
        _fake.TakesCalls = false;
        LeaderboardResult refused = await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Other, "Steam did not load the scores of leaderboard High Score."), refused.Failure);

        _fake.TakesCalls = true;
        _fake.Answering = false;
        Task<LeaderboardResult> waiting = steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None);
        Frames(steam, 2);
        Assert.False(waiting.IsCompleted);
        _fake.Posted.Enqueue(new SteamEvent.Closing());
        LeaderboardResult closed = await Loaded(steam, waiting);
        Assert.Equal(LeaderboardError.NotConnected, closed.Failure?.Error);
    }

    /// <summary>What is being loaded as the game stops is let go of: its task is cancelled.</summary>
    [Fact]
    public async Task ALoadIsLetGoOfAsTheGameStops()
    {
        Steam steam = Connected();
        _fake.Answering = false;
        using var stopping = new CancellationTokenSource();
        Task<LeaderboardResult> loading = steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, stopping.Token);
        Frames(steam, 2);
        Assert.False(loading.IsCompleted);

        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading);
    }

    /// <summary>A leaderboard is looked for once, by two loads at once and every one after.</summary>
    [Fact]
    public async Task ALeaderboardIsFoundOnce()
    {
        Steam steam = Connected();
        Task<LeaderboardResult> first = steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None);
        Task<LeaderboardResult> second = steam.Leaderboards.Load(_highScore, LeaderboardScope.Friends, 10, CancellationToken.None);
        await Loaded(steam, first);
        await Loaded(steam, second);
        await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.AroundPlayer, 10, CancellationToken.None));
        Assert.Single(_fake.Calls, call => call.StartsWith("find ", StringComparison.Ordinal));
    }

    /// <summary>A leaderboard Steamworks sorts the other way from its Order in Project Settings is said: Steam's sort is what counts.</summary>
    [Fact]
    public async Task ASortUnlikeTheOrderIsSaid()
    {
        Steam steam = Connected();
        _fake.Leaderboards["High Score"] = new FakeBoard("High Score", SteamLeaderboardSort.Ascending, SteamLeaderboardDisplay.Numeric);
        LogReader log = LogReader.FromNow();
        await Loaded(steam, steam.Leaderboards.Load(_highScore, LeaderboardScope.Top, 10, CancellationToken.None));
        Assert.Equal(
            ["Leaderboards.HighScore is Higher Is Better in Project Settings > Leaderboards, but Steam ranks the lowest score first on leaderboard High Score, by its Sort Method in Steamworks: make the two the same"],
            SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Gives the leaderboard of <paramref name="id"/> <paramref name="count"/> rivals, Rival 1 best with 3000, each next 100 less, their names known.</summary>
    private void Rivals(int count, string id = "High Score")
    {
        var board = new FakeBoard(id, SteamLeaderboardSort.Descending, SteamLeaderboardDisplay.Numeric);
        _fake.Leaderboards[id] = board;
        for (int rival = 1; rival <= count; rival++)
        {
            board.Keep(Rival(rival), 3100 - (100 * rival));
            _fake.Names[Rival(rival)] = $"Rival {rival}";
        }
    }

    private static ulong Rival(int rival) => 76561198000000000 + (ulong)rival;

    private int Uploads() => _fake.Calls.Count(call => call.StartsWith("upload ", StringComparison.Ordinal));

    /// <summary>Runs frames until <paramref name="loading"/> is answered, twenty at most, then its answer.</summary>
    private static async Task<LeaderboardResult> Loaded(Steam steam, Task<LeaderboardResult> loading)
    {
        for (int frame = 0; frame < 20 && !loading.IsCompleted; frame++)
        {
            steam.Step();
        }

        Assert.True(loading.IsCompleted, "it was never answered");
        return await loading;
    }

    private static void Frames(Steam steam, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            steam.Step();
        }
    }

    private Steam Made() => new(_fake, _settings, new AchievementsSettings(), () => _clock.Now);

    private Steam Connected()
    {
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        return steam;
    }
}
