using Abyss.Core;

namespace Abyss.Leaderboards.Tests;

/// <summary>
/// The <see cref="PlayerLeaderboards"/> service against a stand-in service: what is submitted - only a score that
/// beats the best, by the leaderboard's order, and of what came before the pick, the best as it is made - which
/// service is picked, a load asked on the engine thread whenever and wherever it is made, and what can't be loaded
/// answered as a failure.
/// </summary>
[Collection(LeaderboardsLog.Name)]
public sealed class PlayerLeaderboardsTests
{
    private static readonly LeaderboardKey HighScore = new("HighScore");
    private static readonly LeaderboardKey BestTime = new("BestTime");
    private static readonly LeaderboardKey Unnamed = new("Unnamed");

    private readonly Pump _engine = new();

    private readonly LeaderboardsSettings _settings = new()
    {
        Leaderboards =
        [
            new() { Name = "HighScore", Id = "High Score" },
            new() { Name = "BestTime", Id = "Best Time", Order = LeaderboardOrder.LowerIsBetter, Format = LeaderboardFormat.Milliseconds },
            new() { Name = "Unnamed", Id = string.Empty },
        ],
    };

    /// <summary>
    /// A score is sent only where it beats the best the game submitted to its leaderboard: the higher where higher
    /// is better, the lower where lower is, so the same score made every frame is sent once.
    /// </summary>
    [Fact]
    public void AScoreIsSentOnlyWhereItBeatsTheBest()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Started(service);

        leaderboards.Submit(HighScore, 100);
        leaderboards.Submit(HighScore, 50);
        leaderboards.Submit(HighScore, 100);
        leaderboards.Submit(HighScore, 150);
        leaderboards.Submit(BestTime, 9000);
        leaderboards.Submit(BestTime, 9500);
        leaderboards.Submit(BestTime, 9000);
        leaderboards.Submit(BestTime, 8000);

        Assert.Equal(["submit High Score 100", "submit High Score 150", "submit Best Time 9000", "submit Best Time 8000"], service.Calls);
    }

    /// <summary>
    /// Of what the game submits before the service is picked, as its plugins build, the best of each leaderboard is
    /// sent as the pick is made.
    /// </summary>
    [Fact]
    public void TheBestSubmittedBeforeThePickIsSentAsItIsMade()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Made(service);
        leaderboards.Submit(HighScore, 100);
        leaderboards.Submit(HighScore, 300);
        leaderboards.Submit(HighScore, 200);
        leaderboards.Submit(BestTime, 9000);
        leaderboards.Submit(BestTime, 8000);
        Assert.Null(leaderboards.Service);
        Assert.Empty(service.Calls);

        LogReader log = LogReader.FromNow();
        Start(leaderboards, inEditor: false, editorService: null);
        Assert.Equal("Fake", leaderboards.Service);
        Assert.Equal(["submit High Score 300", "submit Best Time 8000"], service.Calls);
        Assert.Equal(["leaderboards are kept by Fake"], LeaderboardsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// In the editor the editor's service keeps the leaderboards, whatever else runs; a build uses the first given
    /// that runs where it does; one where none runs says so, and answers a load with why there are no scores.
    /// </summary>
    [Fact]
    public async Task TheServiceIsPickedForWhereTheGamePlays()
    {
        var real = new FakeService("Real");
        var test = new FakeService("Test");
        PlayerLeaderboards editor = Made(real);
        Start(editor, inEditor: true, editorService: test);
        Assert.Equal("Test", editor.Service);

        var away = new FakeService("Away") { RunsHere = false };
        PlayerLeaderboards build = Made(away, new FakeService("First"), new FakeService("Second"));
        Start(build, inEditor: false, editorService: null);
        Assert.Equal("First", build.Service);

        LogReader log = LogReader.FromNow();
        PlayerLeaderboards nowhere = Made(away);
        Start(nowhere, inEditor: false, editorService: null);
        Assert.Null(nowhere.Service);
        nowhere.Submit(HighScore, 100);
        LeaderboardResult result = await _engine.Until(_engine.Within(() => nowhere.Load(HighScore, LeaderboardScope.Top, 10)));
        Assert.Empty(result.Entries);
        Assert.Equal(LeaderboardError.NoService, result.Failure?.Error);
        Assert.False(result.Failure?.CanRetry);
        Assert.Empty(away.Calls);
        Assert.Equal(["no leaderboard service runs where the game does, so its scores are kept nowhere"], LeaderboardsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// A load asks the service on the engine thread, though it is made on another, and answers what the service
    /// answered; one made on the engine thread asks at once. Every score is loaded unless a span is asked for.
    /// </summary>
    [Fact]
    public async Task ALoadAsksTheServiceOnTheEngineThread()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Started(service);

        Task<LeaderboardResult> elsewhere = Task.Run(() => leaderboards.Load(BestTime, LeaderboardScope.AroundPlayer, 5));
        LeaderboardResult result = await _engine.Until(elsewhere);
        Assert.Equal(["load Best Time AroundPlayer 5 AllTime"], service.Calls);
        Assert.Same(_engine, Assert.Single(service.LoadedOn));
        Assert.Equal(new LeaderboardEntry(1, "Player", 7, IsPlayer: true), Assert.Single(result.Entries));
        Assert.Equal(1, result.Total);
        Assert.Null(result.Failure);

        Task<LeaderboardResult> here = _engine.Within(() => leaderboards.Load(HighScore, LeaderboardScope.Friends, 100, LeaderboardSpan.ThisWeek));
        Assert.True(here.IsCompleted);
        Assert.Equal("load High Score Friends 100 ThisWeek", service.Calls[^1]);
    }

    /// <summary>
    /// Show opens the service's own screen, of one leaderboard or of all; where the service has none, or no service
    /// runs, it opens nothing and the log says why, once.
    /// </summary>
    [Fact]
    public void ShowOpensTheServicesScreenWhereItHasOne()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Started(service);
        Assert.True(leaderboards.CanShow);
        leaderboards.Show();
        leaderboards.Show(BestTime, LeaderboardSpan.Today);
        leaderboards.Show(HighScore);
        Assert.Equal(["show all", "show Best Time Today", "show High Score AllTime"], service.Calls);

        LogReader log = LogReader.FromNow();
        leaderboards.Show(new LeaderboardKey("Nowhere"));
        Assert.Equal(["Leaderboards.Nowhere is not in Project Settings > Leaderboards, or has no ID"], LeaderboardsLog.Said(log, LogSeverity.Error));

        service.CanShow = false;
        Assert.False(leaderboards.CanShow);
        leaderboards.Show();
        leaderboards.Show(BestTime);
        Assert.Equal(3, service.Calls.Count);
        Assert.Equal(["Fake has no leaderboard screen of its own, so Show opens none: draw the scores Load answers, where CanShow is false"], LeaderboardsLog.Said(log, LogSeverity.Warning));

        PlayerLeaderboards nowhere = Started(new FakeService { RunsHere = false });
        Assert.False(nowhere.CanShow);
        nowhere.Show();
        Assert.Equal(["no leaderboard service runs where the game does, so there is no leaderboard screen to show"], LeaderboardsLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>A load made before the game starts, as its plugins build, waits for the service to be picked, then asks it.</summary>
    [Fact]
    public async Task ALoadBeforeTheStartWaitsForIt()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Made(service);
        Task<LeaderboardResult> loading = _engine.Within(() => leaderboards.Load(HighScore, LeaderboardScope.Top, 10));
        _engine.Drain();
        Assert.False(loading.IsCompleted);
        Assert.Empty(service.Calls);

        Start(leaderboards, inEditor: false, editorService: null);
        LeaderboardResult result = await _engine.Until(loading);
        Assert.Null(result.Failure);
        Assert.Equal(["load High Score Top 10 AllTime"], service.Calls);
    }

    /// <summary>
    /// A leaderboard not in Project Settings, or with no ID, is said once and answered as unknown; a service that
    /// throws, or answers nothing, is answered as a failure saying so, never thrown to the game.
    /// </summary>
    [Fact]
    public async Task WhatCantBeLoadedIsAnsweredAsAFailure()
    {
        var service = new FakeService();
        PlayerLeaderboards leaderboards = Started(service);
        LogReader log = LogReader.FromNow();

        leaderboards.Submit(new LeaderboardKey("Missing"), 100);
        LeaderboardResult missing = await _engine.Until(_engine.Within(() => leaderboards.Load(new LeaderboardKey("Missing"), LeaderboardScope.Top, 10)));
        LeaderboardResult unnamed = await _engine.Until(_engine.Within(() => leaderboards.Load(Unnamed, LeaderboardScope.Top, 10)));
        Assert.Equal(LeaderboardError.UnknownLeaderboard, missing.Failure?.Error);
        Assert.Equal("Leaderboards.Missing is not in Project Settings > Leaderboards, or has no ID.", missing.Failure?.Message);
        Assert.Equal(LeaderboardError.UnknownLeaderboard, unnamed.Failure?.Error);
        Assert.Empty(service.Calls);
        Assert.Equal(
            ["Leaderboards.Missing is not in Project Settings > Leaderboards, or has no ID", "Leaderboards.Unnamed is not in Project Settings > Leaderboards, or has no ID"],
            LeaderboardsLog.Said(log, LogSeverity.Error));

        service.Answer = _ => throw new InvalidOperationException("Steam is down");
        LeaderboardResult thrown = await _engine.Until(_engine.Within(() => leaderboards.Load(HighScore, LeaderboardScope.Top, 10)));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Other, "Fake failed: Steam is down"), thrown.Failure);
        Assert.Empty(thrown.Entries);

        service.Answer = _ => Task.FromResult<LeaderboardResult>(null!);
        LeaderboardResult nothing = await _engine.Until(_engine.Within(() => leaderboards.Load(HighScore, LeaderboardScope.Top, 10)));
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Other, "Fake answered nothing."), nothing.Failure);
    }

    /// <summary>A load of no scores, or of more than one load takes, is refused as it is made, as the mistake it is.</summary>
    [Fact]
    public void ACountOutsideItsRangeIsRefused()
    {
        PlayerLeaderboards leaderboards = Started(new FakeService());
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = leaderboards.Load(HighScore, LeaderboardScope.Top, 0); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { _ = leaderboards.Load(HighScore, LeaderboardScope.Top, PlayerLeaderboards.MostEntries + 1); });
    }

    /// <summary>What is being loaded as the game stops is let go of: its task is cancelled.</summary>
    [Fact]
    public async Task ALoadIsLetGoOfAsTheGameStops()
    {
        var service = new FakeService
        {
            Answer = async stopping =>
            {
                await Task.Delay(Timeout.Infinite, stopping);
                return new LeaderboardResult([]);
            },
        };
        PlayerLeaderboards leaderboards = Made(service);
        using var stopping = new CancellationTokenSource();
        _engine.Within(() => leaderboards.Start(inEditor: false, editorService: null, stopping.Token));

        Task<LeaderboardResult> loading = _engine.Within(() => leaderboards.Load(HighScore, LeaderboardScope.Top, 10));
        _engine.Drain();
        Assert.False(loading.IsCompleted);

        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _engine.Until(loading));
    }

    /// <summary>A service given after the game started, when the service was picked already, is said and not used.</summary>
    [Fact]
    public void AServiceGivenAfterTheStartIsSaid()
    {
        PlayerLeaderboards leaderboards = Started();
        LogReader log = LogReader.FromNow();
        leaderboards.AddService(new FakeService("Late"));
        Assert.Null(leaderboards.Service);
        Assert.Equal(["Late was given after the game started, when the service was picked already"], LeaderboardsLog.Said(log, LogSeverity.Warning));
    }

    private PlayerLeaderboards Made(params ILeaderboardService[] services)
    {
        var leaderboards = new PlayerLeaderboards(_settings);
        foreach (ILeaderboardService service in services)
        {
            leaderboards.AddService(service);
        }

        return leaderboards;
    }

    private PlayerLeaderboards Started(params ILeaderboardService[] services)
    {
        PlayerLeaderboards leaderboards = Made(services);
        Start(leaderboards, inEditor: false, editorService: null);
        return leaderboards;
    }

    private void Start(PlayerLeaderboards leaderboards, bool inEditor, ILeaderboardService? editorService) =>
        _engine.Within(() => leaderboards.Start(inEditor, editorService, CancellationToken.None));
}
