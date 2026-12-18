using Abyss.Core;

namespace Abyss.Achievements.Tests;

/// <summary>
/// The <see cref="PlayerAchievements"/> service against a stand-in service: which service is picked, what
/// is sent to it - each unlock once, each count of steps once, nothing the player has there already, and
/// what the game did before the pick as soon as it is made - and what is said of a call that can't be kept.
/// </summary>
[Collection(AchievementsLog.Name)]
public sealed class PlayerAchievementsTests
{
    private static readonly AchievementKey FirstWin = new("FirstWin");
    private static readonly AchievementKey Collector = new("Collector");
    private static readonly AchievementKey Veteran = new("Veteran");

    private readonly AchievementsSettings _settings = new()
    {
        Achievements =
        [
            new() { Name = "FirstWin", Id = "ACH_WIN_ONE_GAME" },
            new() { Name = "Collector", Id = "ACH_COLLECTOR", Steps = 100 },
            new() { Name = "Veteran", Id = "ACH_VETERAN" },
            new() { Name = "Unnamed", Id = string.Empty },
        ],
    };

    /// <summary>
    /// An unlock is sent once, however often the game makes it, and never for an achievement the player has
    /// there already, which is theirs before the game unlocks it.
    /// </summary>
    [Fact]
    public void AnUnlockIsSentOnceAndNeverForWhatThePlayerHas()
    {
        var service = new FakeService();
        service.Unlocked.Add("ACH_VETERAN");
        PlayerAchievements achievements = Started(service);

        Assert.False(achievements.IsUnlocked(FirstWin));
        achievements.Unlock(FirstWin);
        achievements.Unlock(FirstWin);
        Assert.True(achievements.IsUnlocked(FirstWin));

        Assert.True(achievements.IsUnlocked(Veteran));
        achievements.Unlock(Veteran);
        Assert.Equal(["unlock ACH_WIN_ONE_GAME"], service.Calls);
    }

    /// <summary>
    /// What the game does before the service is picked, as its plugins build, is kept, and sent as the pick
    /// is made: each count of steps and each unlock, but nothing the player has there already.
    /// </summary>
    [Fact]
    public void WhatTheGameDidBeforeThePickIsSentAsItIsMade()
    {
        var service = new FakeService();
        service.Unlocked.Add("ACH_VETERAN");
        PlayerAchievements achievements = Made(service);
        achievements.Unlock(FirstWin);
        achievements.SetProgress(Collector, 30);
        achievements.Unlock(Veteran);
        Assert.Null(achievements.Service);
        Assert.True(achievements.IsUnlocked(FirstWin));
        Assert.Empty(service.Calls);

        LogReader log = LogReader.FromNow();
        achievements.Start(inEditor: false, editorService: null);
        Assert.Equal("Fake", achievements.Service);
        Assert.Equal(["unlock ACH_WIN_ONE_GAME", "progress ACH_COLLECTOR 30"], service.Calls);
        Assert.Equal(["achievements are kept by Fake"], AchievementsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// A count of steps is sent once, however often the game gives it; more than the achievement has counts as
    /// all of them, the last of which unlocks it; and after that no count is sent.
    /// </summary>
    [Fact]
    public void StepsAreSentOnceAndTheLastUnlocks()
    {
        var service = new FakeService();
        PlayerAchievements achievements = Started(service);

        achievements.SetProgress(Collector, 30);
        achievements.SetProgress(Collector, 30);
        achievements.SetProgress(Collector, 31);
        Assert.False(achievements.IsUnlocked(Collector));
        achievements.SetProgress(Collector, 250);
        Assert.True(achievements.IsUnlocked(Collector));
        achievements.SetProgress(Collector, 40);

        Assert.Equal(["progress ACH_COLLECTOR 30", "progress ACH_COLLECTOR 31", "progress ACH_COLLECTOR 100", "unlock ACH_COLLECTOR"], service.Calls);
    }

    /// <summary>
    /// Steps of an achievement that has none, or below zero, are a mistake, said once however often the game
    /// makes it, and nothing is sent; nor is anything for a key the list no longer has, or that has no ID.
    /// </summary>
    [Fact]
    public void WhatCantBeKeptIsSaidOnce()
    {
        var service = new FakeService();
        PlayerAchievements achievements = Started(service);
        LogReader log = LogReader.FromNow();

        for (int frame = 0; frame < 2; frame++)
        {
            achievements.SetProgress(FirstWin, 1);
            achievements.SetProgress(Collector, -1);
            achievements.Unlock(new AchievementKey("Renamed"));
            Assert.False(achievements.IsUnlocked(new AchievementKey("Renamed")));
            achievements.Unlock(new AchievementKey("Unnamed"));
        }

        Assert.Empty(service.Calls);
        Assert.False(achievements.IsUnlocked(FirstWin));
        Assert.Equal(
            [
                "Achievements.FirstWin has no Steps in Project Settings > Achievements, so Unlock unlocks it, not SetProgress",
                "progress of Achievements.Collector is counted from 0, not -1",
                "Achievements.Renamed is not in Project Settings > Achievements, or has no ID",
                "Achievements.Unnamed is not in Project Settings > Achievements, or has no ID",
            ],
            AchievementsLog.Said(log, LogSeverity.Error));
    }

    /// <summary>
    /// In the editor its own service keeps the achievements, whatever runs there; in a build the first service
    /// given that runs where the game does; where none does, none, said once, and the game's unlocks are its own.
    /// </summary>
    [Fact]
    public void TheEditorKeepsItsOwnAndABuildTheFirstThatRunsThere()
    {
        var steam = new FakeService("Steam");
        var test = new FakeService("Test Achievements");
        PlayerAchievements editor = Made(steam);
        editor.Start(inEditor: true, test);
        editor.Unlock(FirstWin);
        Assert.Equal("Test Achievements", editor.Service);
        Assert.Empty(steam.Calls);
        Assert.Equal(["unlock ACH_WIN_ONE_GAME"], test.Calls);

        var away = new FakeService("Away") { RunsHere = false };
        var first = new FakeService("First");
        var second = new FakeService("Second");
        PlayerAchievements build = Made(away, first, second);
        build.Start(inEditor: false, test);
        Assert.Equal("First", build.Service);

        LogReader log = LogReader.FromNow();
        PlayerAchievements nowhere = Made(away);
        nowhere.Start(inEditor: false, editorService: null);
        nowhere.Unlock(FirstWin);
        Assert.Null(nowhere.Service);
        Assert.True(nowhere.IsUnlocked(FirstWin));
        Assert.Empty(away.Calls);
        Assert.Equal(["no achievement service runs where the game does, so its achievements are kept nowhere"], AchievementsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>A service given once the game started is too late to be picked, and said to be.</summary>
    [Fact]
    public void AServiceGivenOnceTheGameStartedIsTooLate()
    {
        var first = new FakeService("First") { RunsHere = false };
        PlayerAchievements achievements = Started(first);
        LogReader log = LogReader.FromNow();

        achievements.AddService(new FakeService("Late"));
        Assert.Null(achievements.Service);
        Assert.Equal(["Late was given after the game started, when the service was picked already"], AchievementsLog.Said(log, LogSeverity.Warning));
    }

    private PlayerAchievements Made(params IAchievementService[] services)
    {
        var achievements = new PlayerAchievements(_settings);
        foreach (IAchievementService service in services)
        {
            achievements.AddService(service);
        }

        return achievements;
    }

    private PlayerAchievements Started(params IAchievementService[] services)
    {
        PlayerAchievements achievements = Made(services);
        achievements.Start(inEditor: false, editorService: null);
        return achievements;
    }
}
