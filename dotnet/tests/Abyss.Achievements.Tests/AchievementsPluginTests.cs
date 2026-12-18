using Abyss.Core;

namespace Abyss.Achievements.Tests;

/// <summary>
/// The package in a world, as the editor and a built game run it: in the editor the game's achievements are
/// kept by Test Achievements, in the project's cache, whatever service runs there; a build keeps them in the
/// first service a package gave that runs where it does, what the game unlocked as its plugins built sent as
/// it starts; and Project Settings > Achievements gives the game keys and checks its achievements.
/// </summary>
[Collection(AchievementsLog.Name)]
public sealed class AchievementsPluginTests : IDisposable
{
    private static readonly AchievementKey FirstWin = new("FirstWin");

    private readonly string _project = Path.Combine(Path.GetTempPath(), $"abyss-achievements-{Guid.NewGuid():N}");
    private readonly World _world;

    public AchievementsPluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_project, "assets"));
        _world = World.Create();
        _world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_project, "assets"));
        AchievementsSettings.Register(_world);
        Assert.Empty(_world.UseSettings("achievements", """
            {"abyssSettings": 1, "fields": {"Achievements": [{"Name": "FirstWin", "Id": "ACH_WIN_ONE_GAME"}, {"Name": "Collector", "Id": "ACH_COLLECTOR", "Steps": 100}]}}
            """));
    }

    public void Dispose()
    {
        _world.Dispose();
        if (Directory.Exists(_project))
        {
            Directory.Delete(_project, recursive: true);
        }
    }

    /// <summary>
    /// Playing in the editor, Test Achievements keeps the achievements, in the project's cache, though a
    /// service's package gave one that runs there: Play never reaches the player's real account.
    /// </summary>
    [Fact]
    public void InTheEditorTestAchievementsKeepsThem()
    {
        _world.Application.Start(new PlayerSettings(), "Trophies", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestAchievementsPlugin());
        var real = new FakeService("Real");
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AchievementsPlugin());
        playing.AddPlugin(new Giving(real));
        Play(playing);

        PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
        Assert.Equal("Test Achievements", achievements.Service);
        achievements.Unlock(FirstWin);
        Assert.Empty(real.Calls);
        Assert.True(File.Exists(Path.Combine(_project, "cache", TestAchievements.FileName)));
        Assert.True(_world.Services.Get<TestAchievements>().IsUnlocked(_world.Settings<AchievementsSettings>().Of(FirstWin)!));
    }

    /// <summary>
    /// A build keeps its achievements in the first service given that runs where it does, which is sent what
    /// the game unlocked as its plugins built as soon as it is picked; one where none runs keeps them nowhere.
    /// </summary>
    [Fact]
    public void ABuildKeepsThemInTheFirstServiceThatRunsThere()
    {
        _world.Application.Start(new PlayerSettings(), "Trophies", inEditor: false);
        var away = new FakeService("Away") { RunsHere = false };
        var here = new FakeService("Here");
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            playing.AddPlugin(new Giving(away));
            playing.AddPlugin(new Giving(here));
            playing.AddPlugin(new Unlocking(FirstWin));
            Play(playing);

            Assert.Equal("Here", _world.Services.Get<PlayerAchievements>().Service);
            Assert.Equal(["unlock ACH_WIN_ONE_GAME"], here.Calls);
            Assert.Empty(away.Calls);
        }

        LogReader log = LogReader.FromNow();
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AchievementsPlugin());
            Play(playing);

            PlayerAchievements achievements = _world.Services.Get<PlayerAchievements>();
            Assert.Null(achievements.Service);
            achievements.Unlock(FirstWin);
            Assert.True(achievements.IsUnlocked(FirstWin));
        }

        Assert.Equal(["no achievement service runs where the game does, so its achievements are kept nowhere"], AchievementsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// The list gives the game keys, Achievements, by each one's name; each achievement needs a name that is a
    /// key, an ID no other has, and no fewer than zero steps.
    /// </summary>
    [Fact]
    public void TheListGivesKeysAndChecksItsAchievements()
    {
        Assert.Equal(
            [("achievements", "Achievements", "Name", "Achievements", typeof(AchievementKey))],
            typeof(AchievementsSettings).Assembly.GetCustomAttributes(typeof(SettingsKeysAttribute), false).Cast<SettingsKeysAttribute>()
                .Select(keys => (keys.File, keys.List, keys.KeyName, keys.Name, keys.Key)));
        Assert.Empty(_world.CheckSettings("achievements"));

        _world.UseSettings("achievements", """
            {"abyssSettings": 1, "fields": {"Achievements": [
                {"Name": "FirstWin", "Id": ""},
                {"Name": "1st", "Id": "ACH_WIN"},
                {"Name": "Winner", "Id": "ACH_WIN", "Steps": -1}]}}
            """);
        Assert.Equal(
            [
                ("Achievements/0/Id", "Required."),
                ("Achievements/1/Id", "Another item has \"ACH_WIN\" too."),
                ("Achievements/1/Name", "A key's name is letters, digits and _, not starting with a digit."),
                ("Achievements/2/Id", "Another item has \"ACH_WIN\" too."),
                ("Achievements/2/Steps", "Must be from 0 to 1000000000."),
            ],
            _world.CheckSettings("achievements").Select(problem => (problem.Path, problem.Message)).Order());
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

    /// <summary>A service's package: gives <paramref name="service"/> as it builds.</summary>
    private sealed class Giving(IAchievementService service) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<PlayerAchievements>().AddService(service);
    }

    /// <summary>A game that unlocks <paramref name="achievement"/> as its plugin builds, before the service is picked.</summary>
    private sealed class Unlocking(AchievementKey achievement) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<PlayerAchievements>().Unlock(achievement);
    }
}
