using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GameCenter.Tests;

/// <summary>
/// <see cref="GameCenter"/> against a stand-in for GameKit: each achievement by its achievement ID in App Store
/// Connect, what the game does before the player is signed in sent once their achievements are loaded, steps
/// reported as a whole percent, what Game Center didn't keep sent again as GameKit signs the player in again,
/// another player's achievements loaded, and what App Store Connect doesn't have said once.
/// </summary>
[Collection(GameCenterLog.Name)]
public sealed class GameCenterTests
{
    private const string FirstWinId = "net.example.game.first_win";
    private const string Offline = "The Internet connection appears to be offline.";

    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "first_win" };
    private readonly AchievementDefinition _collector = new() { Name = "Collector", Id = "collector", Steps = 3 };
    private readonly AchievementDefinition _gone = new() { Name = "Gone", Id = "gone" };
    private readonly FakeGameCenter _fake = new();
    private readonly AchievementsSettings _achievements = new();
    private readonly GameCenterSettings _settings = new()
    {
        Achievements = [new() { Achievement = new("FirstWin"), Id = FirstWinId }],
    };

    public GameCenterTests()
    {
        _achievements.Achievements = [_firstWin, _collector];
        _fake.Known.Add(new GameCenterProgress(FirstWinId, 0));
        _fake.Known.Add(new GameCenterProgress("collector", 0));
    }

    /// <summary>Off iOS GameKit is asked nothing, and every call does nothing.</summary>
    [Fact]
    public async Task OffIOSNothingIsAskedOrSent()
    {
        GameCenter center = Made(runsHere: false);

        center.Start();
        await center.Authenticated("G:1", null);
        center.Unlock(_firstWin);
        center.SetProgress(_collector, 2);

        Assert.Empty(_fake.Calls);
        Assert.False(center.IsUnlocked(_firstWin));
        Assert.False(center.Loaded);
    }

    /// <summary>
    /// What the game unlocks and counts before GameKit has signed the player in and loaded their achievements
    /// waits, unlocked as far as the game can tell, and is reported in one call once they are: by each one's
    /// achievement ID in App Store Connect, in the order Project Settings lists them.
    /// </summary>
    [Fact]
    public async Task WhatTheGameDoesBeforeThePlayerIsSignedInWaitsForThem()
    {
        LogReader log = LogReader.FromNow();
        GameCenter center = Made();

        center.Start();
        center.SetProgress(_collector, 1);
        center.Unlock(_firstWin);

        Assert.True(center.IsUnlocked(_firstWin));
        Assert.False(center.IsUnlocked(_collector));
        Assert.Equal(["authenticate"], _fake.Calls);

        await _fake.Center!.Authenticated("G:1", null);

        Assert.True(center.Loaded);
        Assert.Equal(["authenticate", "achievements", $"report {FirstWinId} 100, collector 33"], _fake.Calls);
        Assert.Equal(["Game Center has the game's 2 achievements, and how far the player is in each"], GameCenterLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// Steps are reported as a whole percent of the achievement's Steps, rounded down, so only the last
    /// completes it; a percent no further than the last reported sends nothing, and more steps than it has
    /// count as all of them.
    /// </summary>
    [Fact]
    public async Task StepsAreReportedAsAWholePercentRoundedDown()
    {
        var distance = new AchievementDefinition { Name = "Distance", Id = "distance", Steps = 50_000_000 };
        _achievements.Achievements.Add(distance);
        _fake.Known.Add(new GameCenterProgress("distance", 0));
        GameCenter center = await SignedIn();

        center.SetProgress(_collector, 1);
        center.SetProgress(_collector, 1);
        center.SetProgress(_collector, 0);
        center.SetProgress(_collector, 2);
        center.SetProgress(_collector, 250);
        center.Unlock(_collector);
        center.SetProgress(distance, 49_999_999);

        Assert.Equal(["report collector 33", "report collector 66", "report collector 100", "report distance 99"], _fake.Calls);
        Assert.True(center.IsUnlocked(_collector));
        Assert.False(center.IsUnlocked(distance));
    }

    /// <summary>What Game Center keeps of the player's is never reported again, whether the game did it before or after the load.</summary>
    [Fact]
    public async Task WhatThePlayerHasIsNotSentAgain()
    {
        _fake.Known[0] = _fake.Known[0] with { Percent = 100 };
        _fake.Known[1] = _fake.Known[1] with { Percent = 66 };
        GameCenter center = Made();
        center.Start();
        center.Unlock(_firstWin);

        await center.Authenticated("G:1", null);
        center.Unlock(_firstWin);
        center.SetProgress(_collector, 1);
        center.SetProgress(_collector, 2);
        center.Unlock(_collector);

        Assert.Equal(["authenticate", "achievements", "report collector 100"], _fake.Calls);
        Assert.True(center.IsUnlocked(_firstWin));
    }

    /// <summary>
    /// What Game Center didn't keep, as the device was offline, is said once and still counts as the player's; it
    /// is reported again as GameKit signs the player in again, as the game comes back to the front, and once kept
    /// nothing is asked again.
    /// </summary>
    [Fact]
    public async Task WhatGameCenterDidNotKeepIsSentAgainAsThePlayerIsSignedInAgain()
    {
        LogReader log = LogReader.FromNow();
        GameCenter center = await SignedIn();
        _fake.ReportAnswer = () => Task.FromException(new SwiftException(Offline));

        center.Unlock(_firstWin);
        center.SetProgress(_collector, 1);

        Assert.True(center.IsUnlocked(_firstWin));
        Assert.Equal(
            [$"Game Center could not keep how far the player is in the game's achievements, so it is sent again as the game comes back to the front: {Offline}"],
            GameCenterLog.Said(log, LogSeverity.Warning));

        _fake.ReportAnswer = null;
        _fake.Calls.Clear();
        await center.Authenticated("G:1", null);
        Assert.Equal(["achievements", $"report {FirstWinId} 100, collector 33"], _fake.Calls);

        await center.Authenticated("G:1", null);
        Assert.Equal(2, _fake.Calls.Count);
    }

    /// <summary>
    /// Another player signed in as the game comes back to the front has their achievements loaded: until they are,
    /// what the game does waits, and what the last player had counts for nothing.
    /// </summary>
    [Fact]
    public async Task AnotherPlayerHasTheirAchievementsLoaded()
    {
        _fake.Known[0] = _fake.Known[0] with { Percent = 100 };
        GameCenter center = await SignedIn("G:1");
        Assert.True(center.IsUnlocked(_firstWin));

        _fake.Known[0] = _fake.Known[0] with { Percent = 0 };
        var loading = new TaskCompletionSource<List<GameCenterProgress>>();
        _fake.AchievementsAnswer = () => loading.Task;
        Task signingIn = center.Authenticated("G:2", null);

        Assert.False(center.Loaded);
        Assert.False(center.IsUnlocked(_firstWin));
        center.Unlock(_firstWin);
        Assert.Equal(["achievements"], _fake.Calls);

        loading.SetResult([.. _fake.Known]);
        await signingIn;
        Assert.Equal(["achievements", $"report {FirstWinId} 100"], _fake.Calls);
    }

    /// <summary>A player who signs in as the last one's achievements load has their own loaded instead.</summary>
    [Fact]
    public async Task APlayerSignedInAsTheLastOnesLoadHasTheirOwnLoaded()
    {
        var loading = new TaskCompletionSource<List<GameCenterProgress>>();
        _fake.AchievementsAnswer = () => loading.Task;
        GameCenter center = Made();
        center.Start();

        Task first = center.Authenticated("G:1", null);
        await center.Authenticated("G:2", null);
        _fake.AchievementsAnswer = null;
        loading.SetResult([new GameCenterProgress(FirstWinId, 100), new GameCenterProgress("collector", 0)]);
        await first;

        Assert.Equal(["authenticate", "achievements", "achievements"], _fake.Calls);
        Assert.True(center.Loaded);
        Assert.False(center.IsUnlocked(_firstWin));
    }

    /// <summary>
    /// An achievement known by an ID App Store Connect has no achievement of is said once as the achievements load,
    /// what waited for it dropped; calls of it report nothing.
    /// </summary>
    [Fact]
    public async Task AnIdAppStoreConnectHasNotIsSaidOnce()
    {
        _achievements.Achievements.Add(_gone);
        LogReader log = LogReader.FromNow();
        GameCenter center = Made();
        center.Start();
        center.Unlock(_gone);

        await center.Authenticated("G:1", null);
        center.Unlock(_gone);
        center.Unlock(_gone);

        Assert.Equal(["authenticate", "achievements"], _fake.Calls);
        Assert.False(center.IsUnlocked(_gone));
        Assert.Equal(
            ["Achievements.Gone is gone on Game Center, which App Store Connect has no achievement of for the game"],
            GameCenterLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>A player not signed in is said once, with GameKit's words, and what the game unlocks waits until GameKit signs them in.</summary>
    [Fact]
    public async Task APlayerNotSignedInIsSaidOnceAndWhatTheGameDoesWaits()
    {
        const string Cancelled = "The requested operation has been canceled or disabled by the user.";
        LogReader log = LogReader.FromNow();
        GameCenter center = Made();
        center.Start();

        await center.Authenticated(null, Cancelled);
        center.Unlock(_firstWin);
        await center.Authenticated(null, Cancelled);

        Assert.Equal(["authenticate"], _fake.Calls);
        Assert.Equal(
            [$"the player isn't signed in to Game Center, so the game's achievements and scores wait until they are: {Cancelled}"],
            GameCenterLog.Said(log, LogSeverity.Info));

        await center.Authenticated("G:1", null);
        Assert.Equal(["authenticate", "achievements", $"report {FirstWinId} 100"], _fake.Calls);
    }

    /// <summary>A load GameKit fails is said, and what waits keeps waiting until GameKit signs the player in again.</summary>
    [Fact]
    public async Task ALoadThatFailsIsSaidAndTriedAgain()
    {
        _fake.AchievementsAnswer = () => Task.FromException<List<GameCenterProgress>>(new SwiftException(Offline));
        LogReader log = LogReader.FromNow();
        GameCenter center = Made();
        center.Start();

        await center.Authenticated("G:1", null);
        center.Unlock(_firstWin);

        Assert.False(center.Loaded);
        Assert.Equal(
            [$"Game Center could not load the player's achievements, so they wait until the game comes back to the front: {Offline}"],
            GameCenterLog.Said(log, LogSeverity.Warning));

        _fake.AchievementsAnswer = null;
        await center.Authenticated("G:1", null);
        Assert.True(center.Loaded);
        Assert.Equal($"report {FirstWinId} 100", _fake.Calls[^1]);
    }

    /// <summary>An achievement Project Settings > Game Center lists is known by the ID it gives; one it doesn't, by its own.</summary>
    [Fact]
    public void AnAchievementNotListedIsKnownByItsOwnId()
    {
        Assert.Equal(FirstWinId, _settings.IdOf(_firstWin));
        Assert.Equal("collector", _settings.IdOf(_collector));
    }

    private GameCenter Made(bool runsHere = true) => new(_fake, _settings, _achievements, runsHere);

    /// <summary>A Game Center whose player GameKit has signed in, their achievements loaded, and nothing asked since.</summary>
    private async Task<GameCenter> SignedIn(string player = "G:1")
    {
        GameCenter center = Made();
        center.Start();
        await center.Authenticated(player, null);
        _fake.Calls.Clear();
        return center;
    }
}
