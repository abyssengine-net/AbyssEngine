using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// <see cref="GooglePlayGames"/>'s leaderboards against a stand-in for Play Games Services: each by the ID Play
/// Console made for it, scores waiting for the player to be signed in, the scores Play Games loads read as the top,
/// around the player or the friends', what Play Games couldn't do answered as failures, and its own screen opened.
/// </summary>
[Collection(PlayGamesLog.Name)]
public sealed class GooglePlayGamesLeaderboardsTests
{
    private const string HighScoreId = "CgkI0vPx1tUWEAIQBA";

    private readonly LeaderboardDefinition _highScore = new() { Name = "HighScore", Id = "high_score" };
    private readonly LeaderboardDefinition _bestTime = new() { Name = "BestTime", Id = "best_time", Order = LeaderboardOrder.LowerIsBetter, Format = LeaderboardFormat.Milliseconds };
    private readonly FakePlayGames _fake = new();
    private readonly GooglePlayGamesSettings _settings = new()
    {
        ProjectId = "1234567890",
        Leaderboards = [new() { Leaderboard = new("HighScore"), Id = HighScoreId }],
    };

    /// <summary>
    /// A score submitted before Play Games has signed the player in waits, only the best of each leaderboard by its
    /// order, and is sent once they are, by the ID Play Console made or the leaderboard's own; after, each is sent at once.
    /// </summary>
    [Fact]
    public async Task AScoreBeforeTheSignInWaitsAndTheBestIsSent()
    {
        var answer = new TaskCompletionSource<bool>();
        _fake.SignedInAnswer = () => answer.Task;
        GooglePlayGames games = Made();
        Task connecting = games.Connect();

        games.Submit(_highScore, 500);
        games.Submit(_highScore, 800);
        games.Submit(_highScore, 600);
        games.Submit(_bestTime, 9000);
        games.Submit(_bestTime, 8000);
        games.Submit(_bestTime, 8500);
        Assert.Equal(["signed in?"], _fake.Calls);

        answer.SetResult(true);
        await connecting;
        Assert.True(games.SignedIn);
        Assert.Equal(["signed in?", $"score {HighScoreId} 800", "score best_time 8000", "achievements"], _fake.Calls);

        games.Submit(_highScore, 900);
        Assert.Equal($"score {HighScoreId} 900", _fake.Calls[^1]);
    }

    /// <summary>
    /// A load made as Play Games signs the player in waits for its answer; where the player isn't signed in, it is
    /// answered so, and the leaderboard screen isn't opened, the log saying why.
    /// </summary>
    [Fact]
    public async Task ALoadWaitsForTheSignInAndFailsWithoutIt()
    {
        var answer = new TaskCompletionSource<bool>();
        _fake.SignedInAnswer = () => answer.Task;
        GooglePlayGames games = Made();
        Task connecting = games.Connect();
        Task<LeaderboardResult> loading = games.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.False(loading.IsCompleted);

        LogReader log = LogReader.FromNow();
        answer.SetResult(false);
        await connecting;
        LeaderboardResult result = await loading;
        Assert.Empty(result.Entries);
        Assert.Equal(LeaderboardError.NotSignedIn, result.Failure?.Error);
        Assert.Equal("The player isn't signed in to Google Play Games, which signs them in as the game starts and asks again as it comes back to the front: load again once they are.", result.Failure?.Message);

        await games.Show(_highScore, LeaderboardSpan.AllTime);
        Assert.Equal(["signed in?"], _fake.Calls);
        Assert.Equal(["the player isn't signed in to Google Play Games, so its leaderboards can't be shown"], PlayGamesLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>The top is read as Play Games ranks it, best first, with the player's own score where it is on no page, and how many there are.</summary>
    [Fact]
    public async Task TheTopIsReadAsPlayGamesRanksIt()
    {
        GooglePlayGames games = await SignedIn();
        _fake.ScoresAnswer = () => Answered([Row(2, 900), Row(1, 1000), Row(3, 800)], player: new PlayScore(57, "Me", 120, IsPlayer: true), total: 1234);

        LeaderboardResult top = await games.Load(_highScore, LeaderboardScope.Top, 3, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Null(top.Failure);
        Assert.Equal([new LeaderboardEntry(1, "Rival 1", 1000, false), new LeaderboardEntry(2, "Rival 2", 900, false), new LeaderboardEntry(3, "Rival 3", 800, false)], top.Entries);
        Assert.Equal(new LeaderboardEntry(57, "Me", 120, IsPlayer: true), top.Player);
        Assert.Equal(1234, top.Total);
        Assert.Equal($"scores {HighScoreId} {GooglePlayGames.AllTime} public top 3", _fake.Calls[^1]);

        _fake.ScoresAnswer = () => Answered([Row(1, 1000)], player: null, total: -1);
        LeaderboardResult unknown = await games.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.Today, CancellationToken.None);
        Assert.Null(unknown.Player);
        Assert.Null(unknown.Total);
        Assert.Equal($"scores best_time {GooglePlayGames.Daily} public top 10", _fake.Calls[^1]);
    }

    /// <summary>Around the player, the player is in the middle of what Play Games loaded, but where that runs past either end; with no score, the top.</summary>
    [Fact]
    public async Task AroundThePlayerTheyAreInTheMiddle()
    {
        GooglePlayGames games = await SignedIn();
        _fake.ScoresAnswer = () => Answered([.. Enumerable.Range(10, 21).Select(rank => Row(rank, 3000 - rank, isPlayer: rank == 20))], player: null, total: 500);

        LeaderboardResult around = await games.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.ThisWeek, CancellationToken.None);
        Assert.Equal([18, 19, 20, 21, 22], around.Entries.Select(entry => entry.Rank));
        Assert.Equal(20, around.Player?.Rank);
        Assert.True(around.Player?.IsPlayer);
        Assert.Equal($"scores {HighScoreId} {GooglePlayGames.Weekly} public around 5", _fake.Calls[^1]);

        _fake.ScoresAnswer = () => Answered([.. Enumerable.Range(1, 12).Select(rank => Row(rank, 3000 - rank, isPlayer: rank == 2))], player: null, total: 12);
        LeaderboardResult top = await games.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], top.Entries.Select(entry => entry.Rank));

        _fake.ScoresAnswer = () => Answered([.. Enumerable.Range(1, 12).Select(rank => Row(rank, 3000 - rank, isPlayer: rank == 11))], player: null, total: 12);
        LeaderboardResult bottom = await games.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([8, 9, 10, 11, 12], bottom.Entries.Select(entry => entry.Rank));

        _fake.ScoresAnswer = () => Answered([.. Enumerable.Range(1, 12).Select(rank => Row(rank, 3000 - rank))], player: null, total: 12);
        LeaderboardResult none = await games.Load(_highScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([1, 2, 3, 4, 5], none.Entries.Select(entry => entry.Rank));
        Assert.Null(none.Player);
    }

    /// <summary>The friends are all loaded, as many as a load holds, and ranked among themselves from 1, whatever ranks Play Games gave them.</summary>
    [Fact]
    public async Task FriendsAreRankedAmongThemselves()
    {
        GooglePlayGames games = await SignedIn();
        _fake.ScoresAnswer = () => Answered([Row(57, 100), Row(3, 900), Row(10, 400, isPlayer: true)], player: new PlayScore(10, "Rival 10", 400, IsPlayer: true), total: 3);

        LeaderboardResult friends = await games.Load(_highScore, LeaderboardScope.Friends, 2, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal([new LeaderboardEntry(1, "Rival 3", 900, false), new LeaderboardEntry(2, "Rival 10", 400, true)], friends.Entries);
        Assert.Equal(new LeaderboardEntry(2, "Rival 10", 400, true), friends.Player);
        Assert.Equal(3, friends.Total);
        Assert.Equal($"scores {HighScoreId} {GooglePlayGames.AllTime} friends top {PlayerLeaderboards.MostEntries}", _fake.Calls[^1]);
    }

    /// <summary>
    /// What Play Games couldn't do is answered as a failure of its kind: the friends list not shared, no network, the
    /// player signed out, or anything else, with what Play Games said; an order unlike Play Console's is said once.
    /// </summary>
    [Fact]
    public async Task WhatPlayGamesCouldNotDoIsAnsweredAsFailures()
    {
        GooglePlayGames games = await SignedIn();
        (string Problem, LeaderboardError Error, string Message)[] problems =
        [
            ("friends", LeaderboardError.FriendsNotShared, "The player didn't let the game see their friends on Google Play Games, which asked them to."),
            ("network", LeaderboardError.NotConnected, $"Google Play Games could not be reached to load leaderboard {HighScoreId}: no network"),
            ("signin", LeaderboardError.NotSignedIn, "Google Play Games says the player isn't signed in: no network"),
        ];
        foreach ((string problem, LeaderboardError error, string message) in problems)
        {
            _fake.ScoresAnswer = () => Task.FromResult(new PlayScores([], null, -1, LargerIsBetter: true, problem, "no network"));
            LeaderboardResult failed = await games.Load(_highScore, LeaderboardScope.Friends, 10, LeaderboardSpan.AllTime, CancellationToken.None);
            Assert.Equal(new LeaderboardFailure(error, message), failed.Failure);
        }

        _fake.ScoresAnswer = () => Task.FromException<PlayScores>(new JavaException("com.google.android.gms.common.api.ApiException: 26502: CLIENT_RECONNECT_REQUIRED"));
        LeaderboardResult thrown = await games.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Other, $"Google Play Games could not load leaderboard {HighScoreId}: com.google.android.gms.common.api.ApiException: 26502: CLIENT_RECONNECT_REQUIRED"), thrown.Failure);

        LogReader log = LogReader.FromNow();
        _fake.ScoresAnswer = () => Answered([Row(1, 10)], player: null, total: 1);
        await games.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        await games.Load(_bestTime, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(["Leaderboards.BestTime is Lower Is Better in Project Settings > Leaderboards, but Play Console ranks the largest score first on leaderboard best_time: make the two the same"], PlayGamesLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Play Games' own screen opens of one leaderboard, its span first, or of all of them; what Play Games couldn't open is said once.</summary>
    [Fact]
    public async Task PlayGamesOwnScreenOpens()
    {
        GooglePlayGames games = await SignedIn();
        await games.Show(_highScore, LeaderboardSpan.Today);
        await games.Show(null, LeaderboardSpan.AllTime);
        Assert.Equal([$"show {HighScoreId} {GooglePlayGames.Daily}", $"show  {GooglePlayGames.AllTime}"], _fake.Calls.Skip(2));

        LogReader log = LogReader.FromNow();
        _fake.ShowAnswer = () => Task.FromException(new JavaException("com.google.android.gms.common.api.ApiException: 4: SIGN_IN_REQUIRED"));
        await games.Show(_bestTime, LeaderboardSpan.AllTime);
        await games.Show(null, LeaderboardSpan.AllTime);
        Assert.Equal(
            [
                "Google Play Games could not show leaderboard best_time: com.google.android.gms.common.api.ApiException: 4: SIGN_IN_REQUIRED",
                "Google Play Games could not show the game's leaderboards: com.google.android.gms.common.api.ApiException: 4: SIGN_IN_REQUIRED",
            ],
            PlayGamesLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Off Android nothing is asked of Play Games: a score is kept nowhere, and a load fails as no service.</summary>
    [Fact]
    public async Task OffAndroidNothingIsAsked()
    {
        GooglePlayGames games = Made(runsHere: false);
        games.Submit(_highScore, 500);
        LeaderboardResult result = await games.Load(_highScore, LeaderboardScope.Top, 10, LeaderboardSpan.AllTime, CancellationToken.None);
        Assert.Equal(LeaderboardError.NoService, result.Failure?.Error);
        Assert.Empty(_fake.Calls);
    }

    private static PlayScore Row(int rank, long score, bool isPlayer = false) => new(rank, $"Rival {rank}", score, isPlayer);

    private static Task<PlayScores> Answered(List<PlayScore> rows, PlayScore? player, long total) =>
        Task.FromResult(new PlayScores(rows, player, total, LargerIsBetter: true, string.Empty, string.Empty));

    private async Task<GooglePlayGames> SignedIn()
    {
        GooglePlayGames games = Made();
        await games.Connect();
        Assert.True(games.SignedIn);
        return games;
    }

    private GooglePlayGames Made(bool runsHere = true) => new(_fake, _settings, new AchievementsSettings(), runsHere);
}
