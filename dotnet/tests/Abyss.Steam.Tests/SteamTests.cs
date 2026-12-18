using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.Steam.Tests;

/// <summary>
/// The <see cref="Steam"/> service against a stand-in for Steam: how a game connects or plays without
/// Steam, and what it sends - an unlock at once, stats at most once a minute, nothing for a call that
/// changes nothing - and what Steam's events do.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamTests
{
    private static readonly AchievementKey CollectorKey = new("Collector");
    private static readonly SteamStatKey Kills = new("Kills");
    private static readonly SteamStatKey Distance = new("Distance");
    private static readonly SteamStatKey Speed = new("Speed");
    private static readonly SteamStatKey Coins = new("Coins");
    private static readonly SteamDlcKey Soundtrack = new("Soundtrack");

    private readonly AchievementDefinition _firstWin = new() { Name = "FirstWin", Id = "ACH_WIN_ONE_GAME" };
    private readonly AchievementDefinition _collector = new() { Name = "Collector", Id = "ACH_COLLECTOR", Steps = 100 };
    private readonly AchievementDefinition _gone = new() { Name = "Gone", Id = "ACH_GONE" };
    private readonly FakeSteam _fake = new();
    private readonly FakeClock _clock = new();
    private readonly AchievementsSettings _achievements = new();
    private readonly SteamSettings _settings = new()
    {
        AppId = 480,
        Stats =
        [
            new() { Name = "Kills", ApiName = "NumKills", Kind = SteamStatKind.Int },
            new() { Name = "Distance", ApiName = "FeetTraveled", Kind = SteamStatKind.Float },
            new() { Name = "Speed", ApiName = "AverageSpeed", Kind = SteamStatKind.AverageRate },
            new() { Name = "Coins", ApiName = "NumCoins", Kind = SteamStatKind.Int },
        ],
        Dlc = [new() { Name = "Soundtrack", AppId = 110902 }],
        Achievements = [new() { Achievement = CollectorKey, ProgressStat = Coins }],
    };

    public SteamTests()
    {
        _achievements.Achievements = [_firstWin, _collector, _gone];
        _fake.Achievements["ACH_WIN_ONE_GAME"] = false;
        _fake.Achievements["ACH_COLLECTOR"] = false;
        _fake.Ints["NumCoins"] = 0;
        _fake.Ints["NumKills"] = 4;
        _fake.Floats["FeetTraveled"] = 10.5f;
        _fake.Floats["AverageSpeed"] = 0;
    }

    /// <summary>With no App ID the game plays without Steam, said once: nothing is asked of Steam, and every call does nothing.</summary>
    [Fact]
    public void WithoutAnAppIdTheGamePlaysWithoutSteam()
    {
        _settings.AppId = 0;
        LogReader log = LogReader.FromNow();
        Steam steam = Made();

        Assert.False(steam.Start(inEditor: false, headless: false, launched: false));
        Assert.False(steam.Connected);
        Assert.Null(_fake.ConnectedAs);
        Assert.Null(_fake.RestartedAs);
        steam.Unlock(_firstWin);
        steam.AddToStat(Kills, 1);
        steam.Step();
        Assert.Empty(_fake.Calls);
        Assert.Equal(0, steam.Stat(Kills));
        Assert.False(steam.Has(Soundtrack));
        Assert.Equal(["Project Settings > Steam has no App ID, so the game plays without Steam"], SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// A build opened outside Steam is opened again by Steam, as its App ID, and quits without connecting;
    /// one Steam or the editor started, one in the editor, or one whose settings say otherwise connects as it
    /// is; a dedicated server asks nothing of Steam.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, true, "restart")]
    [InlineData(false, false, true, true, "connect")]
    [InlineData(true, false, false, true, "connect")]
    [InlineData(false, false, false, false, "connect")]
    [InlineData(false, true, false, true, "nothing")]
    public void ABuildOpenedOutsideSteamIsOpenedAgainBySteam(bool inEditor, bool headless, bool launched, bool throughSteam, string done)
    {
        _settings.StartThroughSteam = throughSteam;
        Steam steam = Made();

        bool quits = steam.Start(inEditor, headless, launched);

        Assert.Equal(done == "restart", quits);
        Assert.Equal(done == "restart" ? 480u : null, _fake.RestartedAs);
        Assert.Equal(done == "connect" ? 480u : null, _fake.ConnectedAs);
        Assert.Equal(done == "connect", steam.Connected);
    }

    /// <summary>Where Steam refuses the game, its reason is said, and the game plays without Steam.</summary>
    [Fact]
    public void SteamRefusingIsSaidAndTheGamePlaysWithoutIt()
    {
        _fake.Refusal = "Steam isn't running on this computer, or isn't signed in";
        LogReader log = LogReader.FromNow();
        Steam steam = Made();

        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        Assert.False(steam.Connected);
        steam.Unlock(_firstWin);
        Assert.Empty(_fake.Calls);
        Assert.Equal(["Steam isn't running on this computer, or isn't signed in, so the game plays without Steam"], SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>Connected, the game has the player and the language they play it in on Steam, as BCP 47 writes it.</summary>
    [Fact]
    public void ConnectingGivesThePlayerAndTheirLanguage()
    {
        Steam steam = Connected();

        Assert.Equal(new SteamPlayer(76561197960287930, "Gabe"), steam.Player);
        Assert.Equal("pt-BR", steam.Language);
    }

    /// <summary>
    /// An unlock is sent at the end of its frame, so Steam's popup shows at once, and only once: the same
    /// unlock again, every frame, asks and sends nothing.
    /// </summary>
    [Fact]
    public void AnUnlockIsSentAtTheEndOfItsFrameOnce()
    {
        Steam steam = Connected();

        steam.Unlock(_firstWin);
        Assert.Equal(["unlock ACH_WIN_ONE_GAME"], _fake.Calls);
        Assert.True(steam.IsUnlocked(_firstWin));

        steam.Step();
        Assert.Equal(["unlock ACH_WIN_ONE_GAME", "store"], _fake.Calls);

        int asked = _fake.Asked["ACH_WIN_ONE_GAME"];
        for (int frame = 0; frame < 10; frame++)
        {
            steam.Unlock(_firstWin);
            Assert.True(steam.IsUnlocked(_firstWin));
            steam.Step();
        }

        Assert.Equal(["unlock ACH_WIN_ONE_GAME", "store"], _fake.Calls);
        Assert.Equal(asked, _fake.Asked["ACH_WIN_ONE_GAME"]);
    }

    /// <summary>An achievement the player has already is not unlocked again, and Steam is asked of it once.</summary>
    [Fact]
    public void AnAchievementThePlayerHasIsNotUnlockedAgain()
    {
        _fake.Achievements["ACH_WIN_ONE_GAME"] = true;
        Steam steam = Connected();

        for (int frame = 0; frame < 5; frame++)
        {
            steam.Unlock(_firstWin);
            Assert.True(steam.IsUnlocked(_firstWin));
            Assert.False(steam.IsUnlocked(_collector));
            steam.Step();
        }

        Assert.Empty(_fake.Calls);
        Assert.Equal(1, _fake.Asked["ACH_WIN_ONE_GAME"]);
        Assert.Equal(1, _fake.Asked["ACH_COLLECTOR"]);
    }

    /// <summary>
    /// An unlock before Steam has loaded the player's achievements waits for them, the achievement
    /// unlocked meanwhile as the game sees it, and is sent once Steam says it has them.
    /// </summary>
    [Fact]
    public void AnUnlockWaitsForSteamToLoadThePlayersAchievements()
    {
        _fake.Loaded = false;
        Steam steam = Connected();

        steam.Unlock(_firstWin);
        Assert.True(steam.IsUnlocked(_firstWin));
        steam.Step();
        Assert.Empty(_fake.Calls);

        _fake.Loaded = true;
        _fake.Posted.Enqueue(new SteamEvent.StatsReceived(480, SteamResult.Ok, steam.Player.Id));
        steam.Step();
        Assert.Equal(["unlock ACH_WIN_ONE_GAME", "store"], _fake.Calls);
    }

    /// <summary>An unlock Steam never loads the player's achievements for fails once the wait is over, which is said.</summary>
    [Fact]
    public void AnUnlockSteamNeverLoadsForIsSaidToFail()
    {
        _fake.Loaded = false;
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        steam.Unlock(_firstWin);
        _clock.Advance(Steam.LoadWait - TimeSpan.FromSeconds(1));
        steam.Step();
        Assert.Empty(SteamLog.Said(log, LogSeverity.Error));

        _clock.Advance(TimeSpan.FromSeconds(1));
        steam.Step();
        Assert.Empty(_fake.Calls);
        Assert.False(steam.IsUnlocked(_firstWin));
        Assert.Equal(["Steam had not loaded the player's achievements 10 seconds after the game connected, so ACH_WIN_ONE_GAME was not unlocked"], SteamLog.Said(log, LogSeverity.Error));
    }

    /// <summary>
    /// Once Steam has the player's achievements, those Project Settings lists that Steamworks doesn't have are
    /// said; and unlocking one is said once, however often it is asked.
    /// </summary>
    [Fact]
    public void WhatSteamDoesNotHaveIsSaidOnce()
    {
        _fake.Loaded = false;
        _fake.Floats.Remove("AverageSpeed");
        _fake.Ints.Remove("NumKills");
        _fake.Floats["NumKills"] = 0;
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();
        _fake.Loaded = true;
        _fake.Posted.Enqueue(new SteamEvent.StatsReceived(480, SteamResult.Ok, steam.Player.Id));
        steam.Step();

        Assert.Equal(
            [
                "Achievements.Gone is ACH_GONE on Steam, which app 480 has no achievement of in Steamworks",
                "Project Settings > Steam lists the Int stat NumKills, which app 480 has none of in Steamworks, or not of that Type",
                "Project Settings > Steam lists the Average Rate stat AverageSpeed, which app 480 has none of in Steamworks, or not of that Type",
            ],
            SteamLog.Said(log, LogSeverity.Warning));

        for (int frame = 0; frame < 3; frame++)
        {
            steam.Unlock(_gone);
            steam.Step();
        }

        Assert.Equal(["Steam has no achievement ACH_GONE in app 480, which Achievements.Gone names"], SteamLog.Said(log, LogSeverity.Error));
        Assert.Empty(_fake.Calls);
    }

    /// <summary>
    /// Where Steam has the player's achievements as the game connects, and posts nothing of it - as on a second
    /// Play in one process - what of the lists Steamworks doesn't have is said once the first read finds them.
    /// </summary>
    [Fact]
    public void WhatSteamDoesNotHaveIsSaidWhereSteamPostsNothing()
    {
        _fake.Ints.Remove("NumKills");
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        Assert.False(steam.IsUnlocked(_firstWin));
        for (int frame = 0; frame < 3; frame++)
        {
            steam.Step();
        }

        Assert.Equal(
            [
                "Achievements.Gone is ACH_GONE on Steam, which app 480 has no achievement of in Steamworks",
                "Project Settings > Steam lists the Int stat NumKills, which app 480 has none of in Steamworks, or not of that Type",
            ],
            SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// Stats are sent at once where none were sent in the last minute, and else a minute after the last
    /// send, however often they change; <see cref="Steam.Store"/> sends at once.
    /// </summary>
    [Fact]
    public void StatsAreSentAtMostOnceAMinute()
    {
        Steam steam = Connected();

        steam.AddToStat(Kills, 1);
        steam.Step();
        Assert.Equal(["int NumKills 5", "store"], _fake.Calls);

        for (int second = 0; second < 59; second++)
        {
            steam.AddToStat(Kills, 1);
            _clock.Advance(TimeSpan.FromSeconds(1));
            steam.Step();
        }

        Assert.Equal(1, _fake.Stores);
        Assert.Equal(64, steam.Stat(Kills));

        _clock.Advance(TimeSpan.FromSeconds(1));
        steam.Step();
        Assert.Equal(2, _fake.Stores);
        Assert.Equal(64, _fake.Ints["NumKills"]);

        steam.SetStat(Distance, 12.25);
        steam.Store();
        Assert.Equal(3, _fake.Stores);
        Assert.Equal(["float FeetTraveled 12.25", "store"], _fake.Calls[^2..]);

        steam.Step();
        steam.Store();
        Assert.Equal(3, _fake.Stores);
    }

    /// <summary>A stat set to what it is already, or added nothing to, sends nothing, every frame.</summary>
    [Fact]
    public void AStatSetToWhatItIsSendsNothing()
    {
        Steam steam = Connected();

        for (int frame = 0; frame < 5; frame++)
        {
            steam.SetStat(Kills, 4);
            steam.SetStat(Distance, 10.5);
            steam.AddToStat(Kills, 0);
            steam.Step();
        }

        Assert.Empty(_fake.Calls);
        Assert.Equal(4, steam.Stat(Kills));
        Assert.Equal(10.5, steam.Stat(Distance));
    }

    /// <summary>
    /// A stat is changed only as its Type takes: an Int never by a fraction, an Average Rate only by
    /// <see cref="Steam.AddToRate"/>, which Steam averages, and no other by it; each mistake is said.
    /// </summary>
    [Fact]
    public void AStatIsChangedOnlyAsItsTypeTakes()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        steam.SetStat(Kills, 1.5);
        steam.AddToStat(Kills, 0.5);
        steam.SetStat(Speed, 3);
        steam.AddToRate(Kills, 1, TimeSpan.FromSeconds(1));
        steam.AddToRate(Speed, -1, TimeSpan.FromSeconds(1));
        Assert.Empty(_fake.Calls);
        Assert.Equal(
            [
                "SteamStats.Kills is an Int, which can't be 1.5",
                "SteamStats.Kills is an Int, which can't be 4.5",
                "SteamStats.Kills is no Average Rate, so SetStat and AddToStat change it",
                "SteamStats.Speed is added to with a count of zero or more over a time longer than zero",
                "SteamStats.Speed is an Average Rate, which AddToRate changes",
            ],
            SteamLog.Said(log, LogSeverity.Error).Order());

        steam.AddToRate(Speed, 30, TimeSpan.FromSeconds(10));
        steam.Step();
        Assert.Equal(["rate AverageSpeed 30/10s", "store"], _fake.Calls);
        Assert.Equal(3, steam.Stat(Speed));
    }

    /// <summary>Progress toward an achievement is shown once for each step of it, never for one unlocked, and one that is no progress is said.</summary>
    [Fact]
    public void ProgressIsShownOnceForEachStep()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        steam.ShowProgress(CollectorKey, 30, 100);
        steam.ShowProgress(CollectorKey, 30, 100);
        steam.ShowProgress(CollectorKey, 31, 100);
        steam.ShowProgress(CollectorKey, 100, 100);
        steam.Unlock(_collector);
        steam.ShowProgress(CollectorKey, 32, 100);
        steam.Step();

        Assert.Equal(["progress ACH_COLLECTOR 30/100", "progress ACH_COLLECTOR 31/100", "unlock ACH_COLLECTOR", "store"], _fake.Calls);
        Assert.Equal(["progress of Achievements.Collector is shown as a number from 0 up to less than its most, not 100 of 100"], SteamLog.Said(log, LogSeverity.Error));
    }

    /// <summary>
    /// An achievement's steps are counted in the stat Project Settings > Steam counts it in, sent with the stats
    /// and once for each count; one counted in no stat keeps no count on Steam.
    /// </summary>
    [Fact]
    public void StepsAreCountedInTheirStat()
    {
        Steam steam = Connected();

        steam.SetProgress(_collector, 30);
        steam.SetProgress(_collector, 30);
        steam.SetProgress(_firstWin, 1);
        steam.Step();

        Assert.Equal(["int NumCoins 30", "store"], _fake.Calls);
        Assert.Equal(30, steam.Stat(Coins));
    }

    /// <summary>
    /// An achievement Project Settings > Steam gives an API Name of its own is known on Steam by that name and
    /// never by its ID: read, checked, shown and unlocked by it. Listed with no Progress Stat, it keeps no count on Steam.
    /// </summary>
    [Fact]
    public void AnAchievementIsKnownOnSteamByTheApiNameListedForIt()
    {
        AchievementDefinition traveler = new() { Name = "Traveler", Id = "traveler", Steps = 10 };
        _achievements.Achievements = [_firstWin, traveler];
        _settings.Achievements = [new() { Achievement = new("Traveler"), ApiName = "ACH_TRAVEL_FAR_SINGLE" }];
        _fake.Achievements["ACH_TRAVEL_FAR_SINGLE"] = false;
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        Assert.False(steam.IsUnlocked(traveler));
        steam.SetProgress(traveler, 5);
        steam.ShowProgress(new AchievementKey("Traveler"), 5, 10);
        steam.Unlock(traveler);
        steam.Step();

        Assert.Equal(["progress ACH_TRAVEL_FAR_SINGLE 5/10", "unlock ACH_TRAVEL_FAR_SINGLE", "store"], _fake.Calls);
        Assert.True(steam.IsUnlocked(traveler));
        Assert.False(_fake.Asked.ContainsKey("traveler"));
        Assert.Empty(SteamLog.Said(log, LogSeverity.Warning));
        Assert.Empty(SteamLog.Said(log, LogSeverity.Error));
    }

    /// <summary>
    /// The overlay is said to the game as it is shown and hidden, once for each change; a handler that throws
    /// is said, and the others, and the next frame's events, still reach the game.
    /// </summary>
    [Fact]
    public void TheOverlayIsSaidAsItChanges()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();
        List<bool> seen = [];
        steam.OverlayChanged += _ => throw new InvalidOperationException("paused badly");
        steam.OverlayChanged += seen.Add;

        _fake.Posted.Enqueue(new SteamEvent.Overlay(true));
        _fake.Posted.Enqueue(new SteamEvent.Overlay(true));
        steam.Step();
        Assert.True(steam.OverlayShown);
        _fake.Posted.Enqueue(new SteamEvent.Overlay(false));
        steam.Step();

        Assert.Equal([true, false], seen);
        Assert.False(steam.OverlayShown);
        Assert.Equal(2, SteamLog.Said(log, LogSeverity.Error).Count(said => said.StartsWith("a handler of Steam.OverlayChanged threw: System.InvalidOperationException: paused badly", StringComparison.Ordinal)));
    }

    /// <summary>Whether the player has a DLC is asked of Steam once, and a DLC got while the game plays is said to it by its key.</summary>
    [Fact]
    public void ADlcIsAskedOnceAndOneGotIsSaid()
    {
        Steam steam = Connected();
        List<SteamDlcKey> got = [];
        steam.DlcInstalled += got.Add;

        Assert.False(steam.Has(Soundtrack));
        Assert.False(steam.Has(Soundtrack));
        Assert.Equal(["dlc? 110902"], _fake.Calls);

        _fake.Posted.Enqueue(new SteamEvent.DlcInstalled(110902));
        _fake.Posted.Enqueue(new SteamEvent.DlcInstalled(999));
        steam.Step();
        Assert.Equal([Soundtrack], got);
        Assert.True(steam.Has(Soundtrack));
        Assert.Equal(["dlc? 110902"], _fake.Calls);
    }

    /// <summary>Stopping sends what changed and lets go of Steam, once.</summary>
    [Fact]
    public void StoppingSendsWhatChangedAndLetsGo()
    {
        Steam steam = Connected();
        steam.AddToStat(Kills, 1);
        steam.Step();
        steam.AddToStat(Kills, 1);

        steam.Stop();
        steam.Stop();

        Assert.Equal(["int NumKills 5", "store", "int NumKills 6", "store"], _fake.Calls);
        Assert.Equal(1, _fake.Disconnects);
        Assert.False(steam.Connected);
    }

    /// <summary>The Steam client closing leaves the game playing without it, said; stopping still lets go of it.</summary>
    [Fact]
    public void SteamClosingLeavesTheGameWithoutIt()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        _fake.Posted.Enqueue(new SteamEvent.Closing());
        steam.Step();
        Assert.False(steam.Connected);
        steam.Unlock(_firstWin);
        steam.Stop();

        Assert.Empty(_fake.Calls);
        Assert.Equal(1, _fake.Disconnects);
        Assert.Equal(["the Steam client is closing, so the game plays on without Steam"], SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// Stats Steam could not store are sent again a minute on; ones it refused for breaking their rules are
    /// read again from Steam, which put them back. Each is said.
    /// </summary>
    [Fact]
    public void AStoreSteamFailedIsSentAgainLater()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();
        steam.AddToStat(Kills, 1);
        steam.Step();

        _fake.Posted.Enqueue(new SteamEvent.StatsStored(480, 2));
        steam.Step();
        Assert.Equal(1, _fake.Stores);
        _clock.Advance(Steam.StoreEvery);
        steam.Step();
        Assert.Equal(2, _fake.Stores);

        _fake.Ints["NumKills"] = 3;
        _fake.Posted.Enqueue(new SteamEvent.StatsStored(480, SteamResult.InvalidParam));
        steam.Step();
        Assert.Equal(3, steam.Stat(Kills));
        _clock.Advance(Steam.StoreEvery);
        steam.Step();
        Assert.Equal(2, _fake.Stores);
        Assert.Equal(
            [
                "Achievements.Gone is ACH_GONE on Steam, which app 480 has no achievement of in Steamworks",
                "Steam could not store the stats and achievements (result 2); they are sent again later",
                "Steam refused a stat that broke its rules in Steamworks, such as going down where it only goes up, and put it back",
            ],
            SteamLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>A key Project Settings > Steam no longer lists is said once, and does nothing.</summary>
    [Fact]
    public void AKeyNoLongerListedIsSaidOnce()
    {
        LogReader log = LogReader.FromNow();
        Steam steam = Connected();

        for (int frame = 0; frame < 3; frame++)
        {
            steam.ShowProgress(new AchievementKey("Renamed"), 1, 2);
            steam.AddToStat(new SteamStatKey("Renamed"), 1);
            _ = steam.Has(new SteamDlcKey("Renamed"));
        }

        Assert.Empty(_fake.Calls);
        Assert.Equal(
            [
                "Achievements.Renamed is not in Project Settings > Achievements, or has no ID",
                "SteamDlc.Renamed is not in Project Settings > Steam, or has no App ID",
            ],
            SteamLog.Said(log, LogSeverity.Error).Order());
    }

    private Steam Made() => new(_fake, _settings, _achievements, () => _clock.Now);

    private Steam Connected()
    {
        Steam steam = Made();
        Assert.False(steam.Start(inEditor: true, headless: false, launched: false));
        Assert.True(steam.Connected);
        return steam;
    }
}

/// <summary>What the package logs, read by tests one at a time, as the log is the process's.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SteamLog
{
    public const string Name = "Steam's log";

    /// <summary>The package's lines of <paramref name="severity"/> since <paramref name="log"/> began.</summary>
    public static List<string> Said(LogReader log, LogSeverity severity)
    {
        List<LogEntry> read = [];
        log.Read(read);
        return [.. read.Where(entry => entry.Source == "steam" && entry.Severity == severity).Select(entry => entry.Message)];
    }
}
