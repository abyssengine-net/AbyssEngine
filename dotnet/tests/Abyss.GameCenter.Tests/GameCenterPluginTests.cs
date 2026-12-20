using Abyss.Achievements;
using Abyss.Core;
using Abyss.Leaderboards;

namespace Abyss.GameCenter.Tests;

/// <summary>
/// The package in a world, as a built game and the editor run it: a build on iOS has GameKit sign the player
/// in as it starts and keeps its achievements and leaderboards on Game Center; Play in the editor keeps them
/// in Test Achievements and Test Leaderboards and asks nothing of GameKit; and Project Settings > Game Center
/// is checked.
/// </summary>
[Collection(GameCenterLog.Name)]
public sealed class GameCenterPluginTests : IDisposable
{
    private const string FirstWinId = "net.example.game.first_win";
    private const string HighScoreId = "grp.high_score";
    private static readonly AchievementKey FirstWin = new("FirstWin");
    private static readonly LeaderboardKey HighScore = new("HighScore");

    private readonly string _player = Path.Combine(Path.GetTempPath(), $"abyss-game-center-{Guid.NewGuid():N}");
    private readonly FakeGameCenter _fake = new();
    private readonly World _world;

    public GameCenterPluginTests()
    {
        _world = World.Create();
        _world.Preferences.UseFolder(_player);
        AchievementsSettings.Register(_world);
        LeaderboardsSettings.Register(_world);
        GameCenterSettings.Register(_world);
        Assert.Empty(_world.UseSettings("achievements", """
            {"abyssSettings": 1, "fields": {"Achievements": [{"Name": "FirstWin", "Id": "first_win"}]}}
            """));
        Assert.Empty(_world.UseSettings("leaderboards", """
            {"abyssSettings": 1, "fields": {"Leaderboards": [{"Name": "HighScore", "Id": "high_score"}]}}
            """));
        Assert.Empty(_world.UseSettings("game-center", $$$"""
            {"abyssSettings": 1, "fields": {"Achievements": [{"Achievement": "FirstWin", "Id": "{{{FirstWinId}}}"}],
             "Leaderboards": [{"Leaderboard": "HighScore", "Id": "{{{HighScoreId}}}"}]}}
            """));
        _fake.Known.Add(new GameCenterProgress(FirstWinId, 0));
    }

    public void Dispose()
    {
        _world.Dispose();
        if (Directory.Exists(_player))
        {
            Directory.Delete(_player, recursive: true);
        }
    }

    /// <summary>
    /// A build on iOS has GameKit sign the player in as its plugins build, and keeps its achievements and
    /// leaderboards on Game Center once GameKit has: an unlock and a score go by the IDs App Store Connect has.
    /// Off iOS, none keeps them, and GameKit is asked nothing.
    /// </summary>
    [Fact]
    public async Task ABuildOnIOSKeepsItsAchievementsOnGameCenter()
    {
        _world.Application.Start(new PlayerSettings(), "Game", inEditor: false);
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new GameCenterPlugin(_fake, runsHere: true));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
            Assert.Equal("Game Center", achievements.Service);
            Assert.Equal("Game Center", leaderboards.Service);
            Assert.True(leaderboards.CanShow);
            Assert.Equal(["authenticate"], _fake.Calls);
            await _fake.Center!.Authenticated("G:1", null);
            achievements.Unlock(FirstWin);
            leaderboards.Submit(HighScore, 500);
            Assert.Equal(["authenticate", "achievements", $"report {FirstWinId} 100", $"score {HighScoreId} 500"], _fake.Calls);
        }

        var elsewhere = new FakeGameCenter();
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new GameCenterPlugin(elsewhere, runsHere: false));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Null(achievements.Service);
            Assert.Null(_world.Services.Get<PlayerLeaderboards>().Service);
            achievements.Unlock(FirstWin);
            Assert.Empty(elsewhere.Calls);
        }
    }

    /// <summary>Play in the editor keeps the achievements and leaderboards in Test Achievements and Test Leaderboards, so neither reaches a player's Game Center, and GameKit is asked nothing.</summary>
    [Fact]
    public void PlayInTheEditorAsksNothingOfGameKit()
    {
        _world.Application.Start(new PlayerSettings(), "Game", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestAchievementsPlugin());
        editor.AddPlugin(new TestLeaderboardsPlugin());
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new GameCenterPlugin(_fake, runsHere: true));
        Play(playing);

        PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
        PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
        Assert.Equal("Test Achievements", achievements.Service);
        Assert.Equal("Test Leaderboards", leaderboards.Service);
        achievements.Unlock(FirstWin);
        leaderboards.Submit(HighScore, 500);
        for (int frame = 0; frame < 3; frame++)
        {
            _world.StepAsync(1f / 60f);
        }

        Assert.Empty(_fake.Calls);
    }

    /// <summary>
    /// Project Settings > Game Center is checked: each achievement and leaderboard listed once, one of Achievements
    /// or Leaderboards, with an ID of its own, and a reason to see the player's friends, which it starts with.
    /// </summary>
    [Fact]
    public void TheSettingsAreChecked()
    {
        Assert.Empty(_world.CheckSettings("game-center"));

        _world.UseSettings("game-center", """
            {"abyssSettings": 1, "fields": {
             "Achievements": [{"Achievement": "FirstWin", "Id": "grp.same"}, {"Achievement": "FirstWin", "Id": ""},
                              {"Achievement": "Missing", "Id": "grp.same"}],
             "Leaderboards": [{"Leaderboard": "HighScore", "Id": ""}, {"Leaderboard": "Missing", "Id": "grp.board"}],
             "FriendsReason": ""}}
            """);
        Assert.Equal(
            [
                ("Achievements/0/Achievement", "Another item has \"FirstWin\" too."),
                ("Achievements/0/Id", "Another item has \"grp.same\" too."),
                ("Achievements/1/Achievement", "Another item has \"FirstWin\" too."),
                ("Achievements/1/Id", "Required."),
                ("Achievements/2/Achievement", "Achievements has no Missing."),
                ("Achievements/2/Id", "Another item has \"grp.same\" too."),
                ("FriendsReason", "Required."),
                ("Leaderboards/0/Id", "Required."),
                ("Leaderboards/1/Leaderboard", "Leaderboards has no Missing."),
            ],
            _world.CheckSettings("game-center").Select(problem => (problem.Path, problem.Message)).Order());
    }

    /// <summary>Starts the game as the player and the editor do: every plugin's BeforeFirstScene, then Started.</summary>
    private void Play(Schedule playing)
    {
        Task starting = playing.Begin(null, inEditor: _world.Application.InEditor, out _);
        for (int frame = 0; frame < 600 && !starting.IsCompleted; frame++)
        {
            _world.StepAsync(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(starting.IsCompleted, "the game never started");
        playing.Started();
    }
}
