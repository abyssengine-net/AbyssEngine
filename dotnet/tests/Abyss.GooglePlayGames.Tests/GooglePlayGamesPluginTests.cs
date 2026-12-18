using Abyss.Achievements;
using Abyss.Core;

namespace Abyss.GooglePlayGames.Tests;

/// <summary>
/// The package in a world, as a built game and the editor run it: a build on Android keeps its achievements
/// on Play Games once the player's are loaded; Play in the editor keeps them in Test Achievements and asks
/// nothing of Play Games; and Project Settings > Google Play Games is checked.
/// </summary>
[Collection(PlayGamesLog.Name)]
public sealed class GooglePlayGamesPluginTests : IDisposable
{
    private const string FirstWinId = "CgkI0vPx1tUWEAIQAQ";
    private static readonly AchievementKey FirstWin = new("FirstWin");

    private readonly string _player = Path.Combine(Path.GetTempPath(), $"abyss-play-games-{Guid.NewGuid():N}");
    private readonly FakePlayGames _fake = new();
    private readonly World _world;

    public GooglePlayGamesPluginTests()
    {
        _world = World.Create();
        _world.Preferences.UseFolder(_player);
        AchievementsSettings.Register(_world);
        GooglePlayGamesSettings.Register(_world);
        Assert.Empty(_world.UseSettings("achievements", """
            {"abyssSettings": 1, "fields": {"Achievements": [{"Name": "FirstWin", "Id": "first_win"}]}}
            """));
        Assert.Empty(_world.UseSettings("google-play-games", $$$"""
            {"abyssSettings": 1, "fields": {"ProjectId": "1234567890", "Achievements": [{"Achievement": "FirstWin", "Id": "{{{FirstWinId}}}"}]}}
            """));
        _fake.Known.Add(new PlayAchievement(FirstWinId, Unlocked: false, Incremental: false, TotalSteps: 0, CurrentSteps: 0));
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
    /// A build on Android keeps its achievements on Play Games: the player's are loaded as the game starts, and
    /// an unlock goes by the ID Play Console made. Off Android, none keeps them, and nothing is asked.
    /// </summary>
    [Fact]
    public void ABuildOnAndroidKeepsItsAchievementsOnPlayGames()
    {
        _world.Application.Start(new PlayerSettings(), "Game", inEditor: false);
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            playing.AddPlugin(new GooglePlayGamesPlugin(_fake, runsHere: true));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Equal("Google Play Games", achievements.Service);
            Step(() => _fake.Calls.Contains("achievements"));
            achievements.Unlock(FirstWin);
            Assert.Equal(["signed in?", "achievements", $"unlock {FirstWinId}"], _fake.Calls);
        }

        var elsewhere = new FakePlayGames();
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            playing.AddPlugin(new GooglePlayGamesPlugin(elsewhere, runsHere: false));
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Null(achievements.Service);
            achievements.Unlock(FirstWin);
            Assert.Empty(elsewhere.Calls);
        }
    }

    /// <summary>Play in the editor keeps the achievements in Test Achievements, so an unlock reaches no player's Play Games, which is asked nothing.</summary>
    [Fact]
    public void PlayInTheEditorAsksNothingOfPlayGames()
    {
        _world.Application.Start(new PlayerSettings(), "Game", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestAchievementsPlugin());
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new GooglePlayGamesPlugin(_fake, runsHere: true));
        Play(playing);

        PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
        Assert.Equal("Test Achievements", achievements.Service);
        achievements.Unlock(FirstWin);
        for (int frame = 0; frame < 3; frame++)
        {
            _world.StepAsync(1f / 60f);
        }

        Assert.Empty(_fake.Calls);
    }

    /// <summary>
    /// Project Settings > Google Play Games is checked: a project ID of digits, given, and each achievement listed
    /// once, one of Achievements, with an ID of its own.
    /// </summary>
    [Fact]
    public void TheSettingsAreChecked()
    {
        Assert.Empty(_world.CheckSettings("google-play-games"));

        _world.UseSettings("google-play-games", """
            {"abyssSettings": 1, "fields": {"ProjectId": "12345-67890",
             "Achievements": [{"Achievement": "FirstWin", "Id": "CgkI_same"}, {"Achievement": "FirstWin", "Id": ""},
                              {"Achievement": "Missing", "Id": "CgkI_same"}]}}
            """);
        Assert.Equal(
            [
                ("Achievements/0/Achievement", "Another item has \"FirstWin\" too."),
                ("Achievements/0/Id", "Another item has \"CgkI_same\" too."),
                ("Achievements/1/Achievement", "Another item has \"FirstWin\" too."),
                ("Achievements/1/Id", "Required."),
                ("Achievements/2/Achievement", "Achievements has no Missing."),
                ("Achievements/2/Id", "Another item has \"CgkI_same\" too."),
                ("ProjectId", "A project ID is digits alone, such as 1234567890."),
            ],
            _world.CheckSettings("google-play-games").Select(problem => (problem.Path, problem.Message)).Order());

        _world.UseSettings("google-play-games", """{"abyssSettings": 1, "fields": {}}""");
        Assert.Equal(
            [("ProjectId", "Play Console gives each game's Play Games Services a project ID, which a build for Android needs.")],
            _world.CheckSettings("google-play-games").Select(problem => (problem.Path, problem.Message)));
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
