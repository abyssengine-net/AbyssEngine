using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GameCenter.Tests;

/// <summary>
/// <see cref="GameCenter"/>'s leaderboards against a stand-in for GameKit: each by its leaderboard ID in App Store
/// Connect, scores waiting for the player to be signed in and sent again where Game Center didn't keep them, the
/// scores GameKit loads read as the top, around the player or the friends', what GameKit couldn't do answered as
/// failures, and Game Center's own screen opened.
/// </summary>
[Collection(GameCenterLog.Name)]
public sealed class GameCenterLeaderboardsTests
{
    private const string HighScoreId = "grp.high_score";
    private const string Offline = "The Internet connection appears to be offline.";

    private readonly LeaderboardDefinition _highScore = new() { Name = "HighScore", Id = "high_score" };
    private readonly LeaderboardDefinition _bestTime = new() { Name = "BestTime", Id = "best_time", Order = LeaderboardOrder.LowerIsBetter, Format = LeaderboardFormat.Milliseconds };
    private readonly FakeGameCenter _fake = new();
    private readonly GameCenterSettings _settings = new()
    {
        Leaderboards = [new() { Leaderboard = new("HighScore"), Id = HighScoreId }],
    };

    /// <summary>
    /// A score submitted before GameKit has signed the player in waits, only the best of each leaderboard by its
    /// order, and is sent once they are, by the ID App Store Connect has or the leaderboard's own; after, each is
    /// sent at once.
    /// </summary>
    [Fact]
    public async Task AScoreBeforeTheSignInWaitsAndTheBestIsSent()
    {
        GameCenter center = Made();
        center.Start();

        center.Submit(_highScore, 500);
        center.Submit(_highScore, 800);
        center.Submit(_highScore, 600);
        center.Submit(_bestTime, 9000);
        center.Submit(_bestTime, 8000);
        center.Submit(_bestTime, 8500);
        Assert.Equal(["authenticate"], _fake.Calls);

        await center.Authenticated("G:1", null);
        Assert.Equal(["authenticate", $"score {HighScoreId} 800", "score best_time 8000", "achievements"], _fake.Calls);

        center.Submit(_highScore, 900);
        Assert.Equal($"score {HighScoreId} 900", _fake.Calls[^1]);
    }

    /// <summary>
    /// A score Game Center didn't keep is said once and waits, the best of those not kept, until GameKit signs the
    /// player in again, as the game comes back to the front, which sends it.
    /// </summary>
    [Fact]
    public async Task AScoreGameCenterDidNotKeepIsSentAgainAtTheNextSignIn()
    {
        GameCenter center = await SignedIn();
        LogReader log = LogReader.FromNow();
        _fake.SubmitAnswer = () => Task.FromException(new SwiftException(Offline));

        center.Submit(_highScore, 700);
        center.Submit(_highScore, 400);
        Assert.Equal([$"score {HighScoreId} 700", $"score {HighScoreId} 400"], _fake.Calls);
        Assert.Equal(
            [$"Game Center could not keep a score of leaderboard {HighScoreId}, so it is sent again as the game comes back to the front: {Offline}"],
            GameCenterLog.Said(log, LogSeverity.Warning));

        _fake.SubmitAnswer = null;
        _fake.Calls.Clear();
        await center.Authenticated("G:1", null);
        Assert.Equal([$"score {HighScoreId} 700"], _fake.Calls);

        _fake.Calls.Clear();
        await center.Authenticated("G:1", null);
        Assert.Empty(_fake.Calls);
    }

    /// <summary>
    /// A load made as GameKit signs the player in waits for its answer; where the player isn't signed in, it is
    /// answered so, and Game Center's screen isn't opened, the log saying why.
    /// </summary>
    [Fact]
    public async Task ALoadWaitsForTheSignInAndFailsWithoutIt()
    {
        GameCenter center = Made();
        center.Start();
        Task<LeaderboardResult> loading = center.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.False(loading.IsCompleted);

        LogReader log = LogReader.FromNow();
        await center.Authenticated(null, null);
        LeaderboardResult result = await loading;
        Assert.Empty(result.Entries);
        Assert.Equal(LeaderboardError.NotSignedIn, result.Failure?.Error);
        Assert.Equal("The player isn't signed in to Game Center, which signs them in as the game starts and again as it comes back to the front: load again once they are.", result.Failure?.Message);

        await center.Show(_highScore, LeaderboardSpan.AllTime);
        Assert.Equal(["authenticate"], _fake.Calls);
        Assert.Equal(["the player isn't signed in to Game Center, so its leaderboards can't be shown"], GameCenterLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>The top is read as Game Center ranks it, best first, with the player's own score where it is lower, and how many there are.</summary>
    [Fact]
    public async Task TheTopIsReadAsGameCenterRanksIt()
    {
        GameCenter center = await SignedIn();
        _fake.ScoresAnswer = _ => Answered([Row(2, 900), Row(1, 1000), Row(3, 800)], player: new GameCenterScore(57, "Me", 120, IsPlayer: true), total: 1234);

        LeaderboardResult top = await center.Load(_highScore, LeaderboardScope.Top, 3, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Null(top.Failure);
        Assert.Equal([new LeaderboardEntry(1, "Rival 1", 1000, false), new LeaderboardEntry(2, "Rival 2", 900, false), new LeaderboardEntry(3, "Rival 3", 800, false)], top.Entries);
        Assert.Equal(new LeaderboardEntry(57, "Me", 120, IsPlayer: true), top.Player);
        Assert.Equal(1234, top.Total);
        Assert.Equal([$"scores {HighScoreId} {GameCenter.AllTime} public 1 3"], _fake.Calls);

        _fake.ScoresAnswer = _ => Answered([Row(1, 10)], player: null, total: 1);
        LeaderboardResult today = await center.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.Today, CancellationToken.None);
        Assert.Null(today.Player);
        Assert.Equal(1, today.Total);
        Assert.Equal($"scores best_time {GameCenter.Today} public 1 10", _fake.Calls[^1]);
    }

    /// <summary>
    /// Around the player, the top says the player's rank, and the scores around it are loaded from the rank that
    /// puts the player in the middle, but where that runs past either end; where the top has them in the middle
    /// already, or they have no score, the top is all.
    /// </summary>
    [Fact]
    public async Task AroundThePlayerTheyAreInTheMiddle()
    {
        GameCenter center = await SignedIn();
        Ranked(player: 20, total: 500);
        LeaderboardResult around = await center.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.ThisWeek, CancellationToken.None);
        Assert.Equal([18, 19, 20, 21, 22], around.Entries.Select(entry => entry.Rank));
        Assert.Equal(20, around.Player?.Rank);
        Assert.True(around.Player?.IsPlayer);
        Assert.Equal(500, around.Total);
        Assert.Equal([$"scores {HighScoreId} {GameCenter.Week} public 1 5", $"scores {HighScoreId} {GameCenter.Week} public 18 5"], _fake.Calls);

        _fake.Calls.Clear();
        Ranked(player: 2, total: 12);
        LeaderboardResult top = await center.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], top.Entries.Select(entry => entry.Rank));
        Assert.Single(_fake.Calls);

        _fake.Calls.Clear();
        Ranked(player: 11, total: 12);
        LeaderboardResult bottom = await center.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([8, 9, 10, 11, 12], bottom.Entries.Select(entry => entry.Rank));
        Assert.Equal($"scores {HighScoreId} {GameCenter.AllTime} public 8 5", _fake.Calls[^1]);

        _fake.Calls.Clear();
        Ranked(player: null, total: 12);
        LeaderboardResult none = await center.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], none.Entries.Select(entry => entry.Rank));
        Assert.Null(none.Player);
        Assert.Single(_fake.Calls);
    }

    /// <summary>
    /// The friends are all loaded, as many as a load holds, and ranked among themselves from 1, whatever ranks
    /// GameKit gave them; where GameKit's friends leave the player out, their score goes after the friends' as good.
    /// </summary>
    [Fact]
    public async Task FriendsAreRankedAmongThemselves()
    {
        GameCenter center = await SignedIn();
        _fake.ScoresAnswer = _ => Answered([Row(57, 100), Row(3, 900), Row(10, 400, isPlayer: true)], player: new GameCenterScore(10, "Rival 10", 400, IsPlayer: true), total: 3);

        LeaderboardResult friends = await center.Load(_highScore, LeaderboardScope.Friends, 2, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([new LeaderboardEntry(1, "Rival 3", 900, false), new LeaderboardEntry(2, "Rival 10", 400, true)], friends.Entries);
        Assert.Equal(new LeaderboardEntry(2, "Rival 10", 400, true), friends.Player);
        Assert.Equal(3, friends.Total);
        Assert.Equal([$"scores {HighScoreId} {GameCenter.AllTime} friends 1 {GameCenter.Page}"], _fake.Calls);

        _fake.ScoresAnswer = _ => Answered([Row(4, 100), Row(1, 900), Row(2, 400)], player: new GameCenterScore(3, "Me", 400, IsPlayer: true), total: 3);
        LeaderboardResult without = await center.Load(_highScore, LeaderboardScope.Friends, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(
            [new LeaderboardEntry(1, "Rival 1", 900, false), new LeaderboardEntry(2, "Rival 2", 400, false), new LeaderboardEntry(3, "Me", 400, true), new LeaderboardEntry(4, "Rival 4", 100, false)],
            without.Entries);
        Assert.Equal(new LeaderboardEntry(3, "Me", 400, true), without.Player);
        Assert.Equal(4, without.Total);
    }

    /// <summary>
    /// A player with no score has none: GameKit answers their own entry even then, ranked 0 with a score of 0, which
    /// is neither the player's score, nor a reason to load around it, nor a friend's score to rank them among.
    /// </summary>
    [Fact]
    public async Task APlayerGameKitRanksZeroHasNoScore()
    {
        GameCenter center = await SignedIn();
        var none = new GameCenterScore(0, "Me", 0, IsPlayer: true);
        _fake.ScoresAnswer = _ => Answered([Row(1, 1000), Row(2, 900)], player: none, total: 2);

        LeaderboardResult top = await center.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Null(top.Player);
        Assert.Equal([1, 2], top.Entries.Select(entry => entry.Rank));

        _fake.Calls.Clear();
        LeaderboardResult around = await center.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Null(around.Player);
        Assert.Single(_fake.Calls);

        LeaderboardResult friends = await center.Load(_highScore, LeaderboardScope.Friends, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([new LeaderboardEntry(1, "Rival 1", 1000, false), new LeaderboardEntry(2, "Rival 2", 900, false)], friends.Entries);
        Assert.Null(friends.Player);
        Assert.Equal(2, friends.Total);
    }

    /// <summary>
    /// What GameKit couldn't do is answered as a failure of its kind: no such leaderboard, a time span of a recurring
    /// one, the friends list not shared, no network, the player signed out, or anything else, with what GameKit
    /// said; an order unlike App Store Connect's is said once.
    /// </summary>
    [Fact]
    public async Task WhatGameKitCouldNotDoIsAnsweredAsFailures()
    {
        GameCenter center = await SignedIn();
        (string Problem, LeaderboardError Error, string Message)[] problems =
        [
            ("unknown", LeaderboardError.UnknownLeaderboard, $"Leaderboards.HighScore is {HighScoreId} on Game Center, which App Store Connect has no leaderboard of for the game."),
            ("recurring", LeaderboardError.Unsupported, $"Leaderboard {HighScoreId} is recurring in App Store Connect, so its scores are those of its current occurrence, not of Today: load LeaderboardSpan.AllTime."),
            ("friends", LeaderboardError.FriendsNotShared, "The player didn't let the game see their friends on Game Center."),
            ("network", LeaderboardError.NotConnected, $"Game Center could not be reached to load leaderboard {HighScoreId}: {Offline}"),
            ("signin", LeaderboardError.NotSignedIn, $"Game Center says the player isn't signed in: {Offline}"),
        ];
        foreach ((string problem, LeaderboardError error, string message) in problems)
        {
            _fake.ScoresAnswer = _ => Task.FromResult(new GameCenterScores([], null, -1, problem, Offline));
            LeaderboardResult failed = await center.Load(_highScore, LeaderboardScope.Friends, 10, LeaderboardSpan.Today, CancellationToken.None);
            Assert.Equal(new LeaderboardFailure(error, message), failed.Failure);
        }

        _fake.ScoresAnswer = _ => Task.FromException<GameCenterScores>(new SwiftException("The requested operation could not be completed because the leaderboard ID is not valid."));
        LeaderboardResult thrown = await center.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Other, $"Game Center could not load leaderboard {HighScoreId}: The requested operation could not be completed because the leaderboard ID is not valid."), thrown.Failure);

        LogReader log = LogReader.FromNow();
        _fake.ScoresAnswer = _ => Answered([Row(1, 30), Row(2, 30), Row(3, 10)], player: null, total: 3);
        await center.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        await center.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        await center.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(["Leaderboards.BestTime is Lower Is Better in Project Settings > Leaderboards, but App Store Connect ranks the largest score first on leaderboard best_time: make the two the same"], GameCenterLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Game Center's own screen opens of one leaderboard, its span first, or of all of them; what GameKit couldn't open is said once.</summary>
    [Fact]
    public async Task GameCentersOwnScreenOpens()
    {
        GameCenter center = await SignedIn();
        await center.Show(_highScore, LeaderboardSpan.Today);
        await center.Show(null, LeaderboardSpan.AllTime);
        Assert.Equal([$"show {HighScoreId} {GameCenter.Today}", $"show  {GameCenter.AllTime}"], _fake.Calls);

        LogReader log = LogReader.FromNow();
        _fake.ShowAnswer = () => Task.FromException(new SwiftException("The requested operation could not be completed because local player has not been authenticated."));
        await center.Show(_bestTime, LeaderboardSpan.AllTime);
        await center.Show(_bestTime, LeaderboardSpan.AllTime);
        Assert.Equal(
            ["Game Center could not show leaderboard best_time: The requested operation could not be completed because local player has not been authenticated."],
            GameCenterLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Off iOS nothing is asked of GameKit: a score is kept nowhere, and a load fails as no service.</summary>
    [Fact]
    public async Task OffIOSNothingIsAsked()
    {
        GameCenter center = Made(runsHere: false);
        center.Start();
        center.Submit(_highScore, 500);
        LeaderboardResult result = await center.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(LeaderboardError.NoService, result.Failure?.Error);
        Assert.Empty(_fake.Calls);
    }

    /// <summary>A leaderboard Project Settings > Game Center lists is known by the ID it gives; one it doesn't, by its own.</summary>
    [Fact]
    public void ALeaderboardNotListedIsKnownByItsOwnId()
    {
        Assert.Equal(HighScoreId, _settings.IdOf(_highScore));
        Assert.Equal("best_time", _settings.IdOf(_bestTime));
    }

    private static GameCenterScore Row(int rank, long score, bool isPlayer = false) => new(rank, $"Rival {rank}", score, isPlayer);

    private static Task<GameCenterScores> Answered(List<GameCenterScore> rows, GameCenterScore? player, long total) =>
        Task.FromResult(new GameCenterScores(rows, player, total, string.Empty, string.Empty));

    /// <summary>Has GameKit answer the scores of a leaderboard of <paramref name="total"/>, from the rank asked, the player's at <paramref name="player"/>.</summary>
    private void Ranked(int? player, int total) =>
        _fake.ScoresAnswer = from =>
        {
            List<GameCenterScore> rows = [.. Enumerable.Range(from, Math.Max(0, Math.Min(5, total - from + 1))).Select(rank => Row(rank, 3000 - rank, isPlayer: rank == player))];
            return Answered(rows, player is { } rank ? Row(rank, 3000 - rank, isPlayer: true) : null, total);
        };

    private GameCenter Made(bool runsHere = true) => new(_fake, _settings, new AchievementsSettings(), runsHere);

    /// <summary>A Game Center whose player GameKit has signed in, and nothing asked since.</summary>
    private async Task<GameCenter> SignedIn()
    {
        GameCenter center = Made();
        center.Start();
        await center.Authenticated("G:1", null);
        _fake.Calls.Clear();
        return center;
    }
}
