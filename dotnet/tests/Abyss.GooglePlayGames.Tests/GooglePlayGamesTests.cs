using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// <see cref="GooglePlayGames"/> against a stand-in for Play Games Services: each achievement by the ID Play
/// Console made for it, what the game does before the player's achievements are loaded sent once they are,
/// an incremental achievement counted and unlocked by its steps, a standard one unlocked, and what Play
/// Games doesn't have said once.
/// </summary>
[Collection(PlayGamesLog.Name)]
public sealed class GooglePlayGamesTests
{
    private const string FirstWinId = "CgkI0vPx1tUWEAIQAQ";
    private const string CollectorId = "CgkI0vPx1tUWEAIQAg";

    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "first_win" };
    private readonly AchievementDefinition _collector = new() { Name = "Collector", Id = "collector", Steps = 100 };
    private readonly AchievementDefinition _gone = new() { Name = "Gone", Id = "gone" };
    private readonly FakePlayGames _fake = new();
    private readonly AchievementsSettings _achievements = new();
    private readonly GooglePlayGamesSettings _settings = new()
    {
        ProjectId = "1234567890",
        Achievements = [new() { Achievement = new("FirstWin"), Id = FirstWinId }, new() { Achievement = new("Collector"), Id = CollectorId }],
    };

    public GooglePlayGamesTests()
    {
        _achievements.Achievements = [_firstWin, _collector];
        _fake.Known.Add(new PlayAchievement(FirstWinId, Unlocked: false, Incremental: false, TotalSteps: 0, CurrentSteps: 0));
        _fake.Known.Add(new PlayAchievement(CollectorId, Unlocked: false, Incremental: true, TotalSteps: 100, CurrentSteps: 0));
    }

    /// <summary>Off Android nothing is asked of Play Games, and every call does nothing.</summary>
    [Fact]
    public async Task OffAndroidNothingIsAskedOrSent()
    {
        GooglePlayGames games = Made(runsHere: false);

        await games.Connect();
        games.Unlock(_firstWin);
        games.SetProgress(_collector, 30);
        await games.Follow(inBackground: true);
        await games.Follow(inBackground: false);

        Assert.Empty(_fake.Calls);
        Assert.False(games.IsUnlocked(_firstWin));
        Assert.False(games.Loaded);
    }

    /// <summary>
    /// What the game unlocks and counts before Play Games has signed the player in and loaded their achievements
    /// waits, unlocked as far as the game can tell, and is sent once they are loaded: by the IDs Play Console made,
    /// in the order Project Settings lists the achievements.
    /// </summary>
    [Fact]
    public async Task WhatTheGameDoesBeforeTheAchievementsLoadWaitsForThem()
    {
        var signingIn = new TaskCompletionSource<bool>();
        _fake.SignedInAnswer = () => signingIn.Task;
        GooglePlayGames games = Made();

        Task connecting = games.Connect();
        games.SetProgress(_collector, 30);
        games.Unlock(_firstWin);

        Assert.True(games.IsUnlocked(_firstWin));
        Assert.False(games.IsUnlocked(_collector));
        Assert.Equal(["signed in?"], _fake.Calls);

        signingIn.SetResult(true);
        await connecting;

        Assert.True(games.Loaded);
        Assert.Equal(["signed in?", "achievements", $"unlock {FirstWinId}", $"steps {CollectorId} 30"], _fake.Calls);
        Assert.True(games.IsUnlocked(_firstWin));
    }

    /// <summary>
    /// An incremental achievement is counted up to its steps in Play Console, a count no higher than the last
    /// sent nothing, and its last step unlocks it; unlocked, it is set to its last step, as Play Games unlocks
    /// an incremental achievement no other way.
    /// </summary>
    [Fact]
    public async Task AnIncrementalAchievementIsCountedAndUnlockedByItsSteps()
    {
        _achievements.Achievements.Add(_gone);
        _fake.Known.Add(new PlayAchievement("gone", Unlocked: false, Incremental: true, TotalSteps: 10, CurrentSteps: 4));
        GooglePlayGames games = Made();
        await games.Connect();
        _fake.Calls.Clear();

        games.SetProgress(_collector, 30);
        games.SetProgress(_collector, 20);
        games.SetProgress(_collector, 250);
        games.SetProgress(_collector, 100);
        games.Unlock(_gone);

        Assert.Equal([$"steps {CollectorId} 30", $"steps {CollectorId} 100", "steps gone 10"], _fake.Calls);
        Assert.True(games.IsUnlocked(_collector));
        Assert.True(games.IsUnlocked(_gone));
    }

    /// <summary>A standard achievement keeps no count on Play Games, and is unlocked once.</summary>
    [Fact]
    public async Task AStandardAchievementKeepsNoCountAndIsUnlockedOnce()
    {
        _firstWin.Steps = 5;
        GooglePlayGames games = Made();
        await games.Connect();
        _fake.Calls.Clear();

        games.SetProgress(_firstWin, 3);
        games.Unlock(_firstWin);
        games.Unlock(_firstWin);

        Assert.Equal([$"unlock {FirstWinId}"], _fake.Calls);
    }

    /// <summary>What Play Games says the player has is unlocked, and is never sent again, whether the game unlocked it before or after the load.</summary>
    [Fact]
    public async Task WhatThePlayerHasIsNotSentAgain()
    {
        _fake.Known[0] = _fake.Known[0] with { Unlocked = true };
        _fake.Known[1] = _fake.Known[1] with { Unlocked = true, CurrentSteps = 100 };
        GooglePlayGames games = Made();
        games.Unlock(_firstWin);

        await games.Connect();
        games.Unlock(_firstWin);
        games.SetProgress(_collector, 50);
        games.Unlock(_collector);

        Assert.Equal(["signed in?", "achievements"], _fake.Calls);
        Assert.True(games.IsUnlocked(_firstWin));
        Assert.True(games.IsUnlocked(_collector));
    }

    /// <summary>
    /// An achievement known by an ID Play Console has no achievement of, and one whose steps aren't as many as
    /// Play Console's, are said once as the achievements load; calls of one it doesn't have send nothing.
    /// </summary>
    [Fact]
    public async Task AnIdPlayGamesHasNotAndStepsUnlikePlayConsolesAreSaidOnce()
    {
        _achievements.Achievements.Add(_gone);
        _fake.Known[1] = _fake.Known[1] with { TotalSteps = 50 };
        LogReader log = LogReader.FromNow();
        GooglePlayGames games = Made();

        await games.Connect();
        games.Unlock(_gone);
        games.SetProgress(_gone, 1);

        Assert.Equal(
            [
                $"Achievements.Collector takes 100 steps, and {CollectorId} 50 in Play Console, which counts the steps SetProgress gives as its own: give both the same",
                "Achievements.Gone is gone on Google Play Games, which project 1234567890 has no achievement of in Play Console",
            ],
            PlayGamesLog.Said(log, LogSeverity.Warning));
        Assert.Equal(["signed in?", "achievements"], _fake.Calls);
    }

    /// <summary>
    /// A player not signed in is said once, and what the game unlocks waits; the game coming back to the front
    /// asks again, and once they are signed in it is sent. Staying in front asks nothing.
    /// </summary>
    [Fact]
    public async Task APlayerNotSignedInIsAskedAgainAsTheGameComesBack()
    {
        _fake.SignedInAnswer = () => Task.FromResult(false);
        LogReader log = LogReader.FromNow();
        GooglePlayGames games = Made();

        await games.Connect();
        games.Unlock(_firstWin);
        await games.Follow(inBackground: false);
        await games.Follow(inBackground: true);
        await games.Follow(inBackground: false);

        Assert.Equal(["signed in?", "signed in?"], _fake.Calls);
        Assert.Equal(["the player isn't signed in to Google Play Games, so the game's achievements and scores wait until they are"], PlayGamesLog.Said(log, LogSeverity.Info));
        Assert.False(games.Loaded);

        _fake.SignedInAnswer = () => Task.FromResult(true);
        await games.Follow(inBackground: true);
        await games.Follow(inBackground: false);

        Assert.True(games.Loaded);
        Assert.Equal(["signed in?", "signed in?", "signed in?", "achievements", $"unlock {FirstWinId}"], _fake.Calls);
        await games.Follow(inBackground: true);
        await games.Follow(inBackground: false);
        Assert.Equal(5, _fake.Calls.Count);
    }

    /// <summary>A load Play Games fails is said, and what waits keeps waiting until the next, as the game comes back to the front.</summary>
    [Fact]
    public async Task ALoadThatFailsIsSaidAndTriedAgain()
    {
        _fake.AchievementsAnswer = () => Task.FromException<List<PlayAchievement>>(new JavaException("com.google.android.gms.common.api.ApiException: 7: NETWORK_ERROR"));
        LogReader log = LogReader.FromNow();
        GooglePlayGames games = Made();

        await games.Connect();
        games.Unlock(_firstWin);

        Assert.False(games.Loaded);
        Assert.Equal(
            ["Google Play Games could not load the player's achievements, so they wait until the game comes back to the front: com.google.android.gms.common.api.ApiException: 7: NETWORK_ERROR"],
            PlayGamesLog.Said(log, LogSeverity.Warning));

        _fake.AchievementsAnswer = null;
        await games.Follow(inBackground: true);
        await games.Follow(inBackground: false);
        Assert.True(games.Loaded);
        Assert.Equal($"unlock {FirstWinId}", _fake.Calls[^1]);
    }

    /// <summary>An achievement Project Settings > Google Play Games doesn't list is known by its own ID.</summary>
    [Fact]
    public async Task AnAchievementNotListedIsKnownByItsOwnId()
    {
        _settings.Achievements.RemoveAt(0);
        _fake.Known[0] = _fake.Known[0] with { Id = "first_win" };
        GooglePlayGames games = Made();
        await games.Connect();

        games.Unlock(_firstWin);

        Assert.Equal("unlock first_win", _fake.Calls[^1]);
        Assert.Equal("first_win", _settings.IdOf(_firstWin));
        Assert.Equal(CollectorId, _settings.IdOf(_collector));
    }

    private GooglePlayGames Made(bool runsHere = true) => new(_fake, _settings, _achievements, runsHere);
}
