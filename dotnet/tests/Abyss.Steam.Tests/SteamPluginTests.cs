using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.Steam.Tests;

/// <summary>
/// The package in a world, as the editor and a built game run it: Play in the editor connects and Stop
/// lets go, the achievements and leaderboards kept by the editor's own services; a build keeps them on Steam; a build opened
/// outside Steam quits for Steam to open it, and one Steam started plays in the player's Steam language;
/// the editor marks the games it starts with the App ID; and Project Settings > Steam gives the game keys
/// and checks what it lists.
/// </summary>
[Collection(SteamLog.Name)]
public sealed class SteamPluginTests : IDisposable
{
    private static readonly AchievementKey FirstWin = new("FirstWin");
    private static readonly LeaderboardKey Feet = new("Feet");

    private readonly string? _appIdBefore = Environment.GetEnvironmentVariable(SteamPlugin.AppIdVariable);
    private readonly string _player = Path.Combine(Path.GetTempPath(), $"abyss-steam-{Guid.NewGuid():N}");
    private readonly FakeSteam _client = new();
    private readonly World _world;

    public SteamPluginTests()
    {
        _world = World.Create();
        _world.Preferences.UseFolder(_player);
        AchievementsSettings.Register(_world);
        LeaderboardsSettings.Register(_world);
        SteamSettings.Register(_world);
        Assert.Empty(_world.UseSettings("achievements", """
            {"abyssSettings": 1, "fields": {"Achievements": [{"Name": "FirstWin", "Id": "ACH_WIN_ONE_GAME"}, {"Name": "Collector", "Id": "ACH_COLLECTOR", "Steps": 100}]}}
            """));
        Assert.Empty(_world.UseSettings("leaderboards", """
            {"abyssSettings": 1, "fields": {"Leaderboards": [{"Name": "Feet", "Id": "Feet Traveled"}]}}
            """));
        Assert.Empty(_world.UseSettings("steam", """{"abyssSettings": 1, "fields": {"AppId": 480}}"""));
        _client.Achievements["ACH_WIN_ONE_GAME"] = false;
    }

    public void Dispose()
    {
        _world.Dispose();
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, _appIdBefore);
        if (Directory.Exists(_player))
        {
            Directory.Delete(_player, recursive: true);
        }
    }

    /// <summary>
    /// Play in the editor connects as the project's App ID, never opening the game again through Steam; the
    /// achievements are the editor's Test Achievements' to keep, so an unlock reaches no Steam account; and
    /// Stop lets go of Steam, which the next Play connects to again.
    /// </summary>
    [Fact]
    public void PlayInTheEditorConnectsAndStopLetsGo()
    {
        _world.Application.Start(new PlayerSettings(), "Spacewar", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestAchievementsPlugin());
        editor.AddPlugin(new TestLeaderboardsPlugin());
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new SteamPlugin(() => _client));
        Steam steam = _world.Services.Get<Steam>();
        Assert.True(steam.Connected);
        Assert.Equal(480u, _client.ConnectedAs);
        Assert.Null(_client.RestartedAs);
        Assert.False(_world.Application.Quitting);

        Play(playing);
        PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
        Assert.Equal("Test Achievements", achievements.Service);
        achievements.Unlock(FirstWin);
        Assert.True(achievements.IsUnlocked(FirstWin));
        PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
        Assert.Equal("Test Leaderboards", leaderboards.Service);
        leaderboards.Submit(Feet, 1200);
        for (int frame = 0; frame < 3; frame++)
        {
            _world.StepAsync(1f / 60f);
        }

        Assert.DoesNotContain("unlock ACH_WIN_ONE_GAME", _client.Calls);
        Assert.DoesNotContain(_client.Calls, call => call.StartsWith("find ", StringComparison.Ordinal));

        playing.Stop();
        Assert.False(steam.Connected);
        Assert.Equal(1, _client.Disconnects);
        Assert.False(_client.Connected);
    }

    /// <summary>
    /// A build Steam started keeps its achievements on Steam: an unlock is sent by the frame's flow. One where
    /// Steam doesn't run keeps them nowhere, and plays on.
    /// </summary>
    [Fact]
    public void ABuildKeepsItsAchievementsOnSteam()
    {
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, "480");
        _world.Application.Start(new PlayerSettings(), "Spacewar", inEditor: false);
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new SteamPlugin(() => _client));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Equal("Steam", achievements.Service);
            achievements.Unlock(FirstWin);
            Step(() => _client.Calls.Contains("store"));
            Assert.Equal(["unlock ACH_WIN_ONE_GAME", "store"], _client.Calls);
        }

        var refusing = new FakeSteam { Refusal = "Steam isn't running on this computer, or isn't signed in" };
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new SteamPlugin(() => refusing));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Null(achievements.Service);
            achievements.Unlock(FirstWin);
            Assert.True(achievements.IsUnlocked(FirstWin));
            Assert.Empty(refusing.Calls);
        }
    }

    /// <summary>
    /// A build Steam started keeps its leaderboards on Steam: a score is sent by the frame's flow, and a load made
    /// from another thread is answered as Steam answers it, between frames. Steam keeps no daily or weekly scores and
    /// has no leaderboard screen.
    /// </summary>
    [Fact]
    public async Task ABuildKeepsItsLeaderboardsOnSteam()
    {
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, "480");
        _world.Application.Start(new PlayerSettings(), "Spacewar", inEditor: false);
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new SteamPlugin(() => _client));
        Play(playing);

        PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
        Assert.Equal("Steam", leaderboards.Service);
        leaderboards.Submit(Feet, 1200);
        Step(() => _client.Calls.Contains("upload Feet Traveled 1200"));
        Assert.Equal(
            [$"find Feet Traveled {SteamLeaderboardSort.Descending} {SteamLeaderboardDisplay.Numeric}", "upload Feet Traveled 1200"],
            _client.Calls);

        Task<LeaderboardResult> loading = Task.Run(() => leaderboards.Load(Feet, LeaderboardScope.Top, 10));
        Step(() => loading.IsCompleted);
        LeaderboardResult top = await loading;
        Assert.Null(top.Failure);
        Assert.Equal(new LeaderboardEntry(1, "Gabe", 1200, IsPlayer: true), Assert.Single(top.Entries));
        Assert.Equal(top.Entries[0], top.Player);
        Assert.Equal(1, top.Total);

        // Steam keeps each player's best of every score, and has no leaderboard screen.
        Task<LeaderboardResult> weekly = Task.Run(() => leaderboards.Load(Feet, LeaderboardScope.Top, 10, LeaderboardSpan.ThisWeek));
        Step(() => weekly.IsCompleted);
        LeaderboardResult week = await weekly;
        Assert.Empty(week.Entries);
        Assert.Equal(new LeaderboardFailure(LeaderboardError.Unsupported, "Steam keeps no daily or weekly scores, so there are none of ThisWeek on leaderboard Feet Traveled: load LeaderboardSpan.AllTime."), week.Failure);
        Assert.False(leaderboards.CanShow);
    }

    /// <summary>
    /// A build opened outside Steam - from its folder, with no App ID in its environment - asks Steam to
    /// open it again and quits, never connecting; one Steam opened, whose environment has the App ID,
    /// connects as it is.
    /// </summary>
    [Fact]
    public void ABuildOpenedOutsideSteamQuitsForSteamToOpenIt()
    {
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, null);
        _world.Application.Start(new PlayerSettings(), "Spacewar", inEditor: false);
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new SteamPlugin(() => _client));

        Assert.Equal(480u, _client.RestartedAs);
        Assert.True(_world.Application.Quitting);
        Assert.False(_world.Services.Get<Steam>().Connected);
        Assert.Null(_client.ConnectedAs);
    }

    /// <summary>
    /// A build Steam opened connects, and starts in the language the player plays it in on Steam where
    /// the game has it and the player chose none in the game; the editor's Game panel keeps its own.
    /// </summary>
    [Fact]
    public void ABuildSteamOpenedPlaysInThePlayersSteamLanguage()
    {
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, "480");
        _world.Localization.Use(new LocalizationSettings { Enabled = true, Languages = ["en", "pt-BR"], Default = "en", SystemLanguage = false });
        _world.Application.Start(new PlayerSettings(), "Spacewar", inEditor: false);
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new SteamPlugin(() => _client));

        Assert.Null(_client.RestartedAs);
        Assert.False(_world.Application.Quitting);
        Assert.True(_world.Services.Get<Steam>().Connected);
        Assert.Equal("pt-BR", _world.Localization.Language.Code);
    }

    /// <summary>
    /// The editor puts the project's App ID in its environment, so a game Build And Run starts plays as
    /// one Steam started; a project with none leaves it as it was.
    /// </summary>
    [Fact]
    public void TheEditorMarksTheGamesItStartsWithTheAppId()
    {
        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, null);
        using (var editor = new Schedule(_world))
        {
            editor.AddPlugin(new SteamEditorPlugin());
            Assert.Equal("480", Environment.GetEnvironmentVariable(SteamPlugin.AppIdVariable));
        }

        Environment.SetEnvironmentVariable(SteamPlugin.AppIdVariable, null);
        _world.UseSettings("steam", """{"abyssSettings": 1, "fields": {"AppId": 0}}""");
        using (var editor = new Schedule(_world))
        {
            editor.AddPlugin(new SteamEditorPlugin());
            Assert.Null(Environment.GetEnvironmentVariable(SteamPlugin.AppIdVariable));
        }
    }

    /// <summary>
    /// The lists give the game keys, SteamStats, SteamDlc and SteamPresence, by each one's name; each stat needs an
    /// API Name Steam takes that no other has, each DLC an App ID of its own, the game an App ID, each rich presence
    /// a token no other has, # and a name Steam takes, where it has one, and each achievement listed one of Project
    /// Settings > Achievements, listed once, with an API Name Steam takes that no other has where it has one, and
    /// counted in a stat that can count where it is; one listed alone is fine.
    /// </summary>
    [Fact]
    public void TheListsGiveKeysAndTheSettingsAreChecked()
    {
        Assert.Equal(
            [
                ("steam", "Dlc", "Name", "SteamDlc", typeof(SteamDlcKey)),
                ("steam", "RichPresence", "Name", "SteamPresence", typeof(SteamPresenceKey)),
                ("steam", "Stats", "Name", "SteamStats", typeof(SteamStatKey)),
            ],
            typeof(SteamSettings).Assembly.GetCustomAttributes(typeof(SettingsKeysAttribute), false).Cast<SettingsKeysAttribute>()
                .Where(keys => keys.File == "steam")
                .Select(keys => (keys.File, keys.List, keys.KeyName, keys.Name, keys.Key)).OrderBy(keys => keys.List, StringComparer.Ordinal));
        Assert.Empty(_world.CheckSettings("steam"));

        string tooLong = new('A', 128);
        _world.UseSettings("steam", """
            {"abyssSettings": 1, "fields": {"AppId": 480,
             "Stats": [{"Name": "Kills", "ApiName": "NumKills"}, {"Name": "Deaths", "ApiName": "NumKills", "Kind": "Float"},
                       {"Name": "Speed", "ApiName": "TOO_LONG", "Kind": "AverageRate"}],
             "Dlc": [{"Name": "Soundtrack", "AppId": 0}, {"Name": "Art", "AppId": 480}, {"Name": "Maps", "AppId": 110902}, {"Name": "Skins", "AppId": 110902}],
             "Achievements": [{"Achievement": "Collector", "ProgressStat": "Kills"}, {"Achievement": "Collector", "ApiName": "ACH_SAME", "ProgressStat": "Speed"},
                              {"Achievement": "Renamed", "ApiName": "ACH_SAME", "ProgressStat": "Gone"}, {"Achievement": "FirstWin", "ApiName": "TOO_LONG"}, {"Achievement": "Missing"}],
             "RichPresence": [{"Name": "AtLevel"}, {"Name": "InMenu"}, {"Name": "Paused", "Token": "Status_Paused"}, {"Name": "Lost", "Token": "#Lost Game"},
                              {"Name": "Won", "Token": "#"}, {"Name": "Long", "Token": "#LONG_TOKEN"}, {"Name": "Same", "Token": "#Twice"}, {"Name": "Again", "Token": "#Twice"}]}}
            """.Replace("TOO_LONG", tooLong, StringComparison.Ordinal).Replace("LONG_TOKEN", new string('T', 255), StringComparison.Ordinal));
        Assert.Equal(
            [
                ("Achievements/0/Achievement", "Another item has \"Collector\" too."),
                ("Achievements/1/Achievement", "Another item has \"Collector\" too."),
                ("Achievements/1/ApiName", "Another item has \"ACH_SAME\" too."),
                ("Achievements/1/ProgressStat", "An Average Rate stat can't count an achievement's steps."),
                ("Achievements/2/Achievement", "Achievements has no Renamed."),
                ("Achievements/2/ApiName", "Another item has \"ACH_SAME\" too."),
                ("Achievements/2/ProgressStat", "SteamStats has no Gone."),
                ("Achievements/3/ApiName", "Steam takes an API Name of 127 bytes at most."),
                ("Achievements/4/Achievement", "Achievements has no Missing."),
                ("Dlc/0/AppId", "Steamworks gives each DLC an App ID of its own."),
                ("Dlc/1/AppId", "This is the game's own App ID. Each DLC has its own."),
                ("Dlc/2/AppId", "Another item has 110902 too."),
                ("Dlc/3/AppId", "Another item has 110902 too."),
                ("RichPresence/2/Token", "A token is # and a name with no spaces, as your rich presence file writes it: #AtLevel."),
                ("RichPresence/3/Token", "A token is # and a name with no spaces, as your rich presence file writes it: #AtLevel."),
                ("RichPresence/4/Token", "A token is # and a name with no spaces, as your rich presence file writes it: #AtLevel."),
                ("RichPresence/5/Token", "Steam takes a token of 255 bytes at most."),
                ("RichPresence/6/Token", "Another item has \"#Twice\" too."),
                ("RichPresence/7/Token", "Another item has \"#Twice\" too."),
                ("Stats/0/ApiName", "Another item has \"NumKills\" too."),
                ("Stats/1/ApiName", "Another item has \"NumKills\" too."),
                ("Stats/2/ApiName", "Steam takes an API Name of 127 bytes at most."),
            ],
            _world.CheckSettings("steam").Select(problem => (problem.Path, problem.Message)).Order());

        _world.UseSettings("steam", """{"abyssSettings": 1, "fields": {"AppId": 0}}""");
        Assert.Equal(
            [("AppId", "Steamworks gives each game an App ID. 480 is Valve's Spacewar, for trying Steam out.")],
            _world.CheckSettings("steam").Select(problem => (problem.Path, problem.Message)));
    }

    /// <summary>Starts the game as the player and the editor do: every plugin's BeforeFirstScene, then Started.</summary>
    private void Play(Schedule playing)
    {
        Task starting = playing.Begin(null, inEditor: _world.Application.InEditor, out _);
        Step(() => starting.IsCompleted);
        playing.Started();
    }

    private void Step(Func<bool> done)
    {
        for (int frame = 0; frame < 600 && !done(); frame++)
        {
            _world.StepAsync(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }
}
