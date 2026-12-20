using Abyss.Core;

namespace Abyss.Leaderboards.Tests;

/// <summary>
/// The package in a world, as the editor and a built game run it: in the editor the game's leaderboards are kept by
/// Test Leaderboards, in the project's cache, whatever service runs there, and the game loads them as it starts; a
/// build keeps them in the first service a package gave that runs where it does, the best the game submitted as its
/// plugins built sent as it starts; and Project Settings > Leaderboards gives the game keys and checks its leaderboards.
/// </summary>
[Collection(LeaderboardsLog.Name)]
public sealed class LeaderboardsPluginTests : IDisposable
{
    private static readonly LeaderboardKey HighScore = new("HighScore");

    private readonly string _project = Path.Combine(Path.GetTempPath(), $"abyss-leaderboards-{Guid.NewGuid():N}");
    private readonly World _world;

    public LeaderboardsPluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_project, "assets"));
        _world = World.Create();
        _world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_project, "assets"));
        LeaderboardsSettings.Register(_world);
        Assert.Empty(_world.UseSettings("leaderboards", """
            {"abyssSettings": 1, "fields": {"Leaderboards": [{"Name": "HighScore", "Id": "High Score"}, {"Name": "BestTime", "Id": "Best Time", "Order": "LowerIsBetter", "Format": "Milliseconds"}]}}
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
    /// Playing in the editor, Test Leaderboards keeps the leaderboards, in the project's cache, though a service's
    /// package gave one that runs there, and the game's own start loads them from it: Play never reaches the
    /// player's real account. Show opens the Test Leaderboards window, and every span loads the same scores.
    /// </summary>
    [Fact]
    public void InTheEditorTestLeaderboardsKeepsThem()
    {
        _world.Application.Start(new PlayerSettings(), "Racer", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestLeaderboardsPlugin());
        var real = new FakeService("Real");
        LeaderboardResult? loaded = null;
        LeaderboardResult? today = null;
        using var playing = new Schedule(_world);
        playing.AddPlugin(new LeaderboardsPlugin());
        playing.AddPlugin(new Giving(real));
        playing.AddPlugin(new AtStart(async start =>
        {
            PlayerLeaderboards leaderboards = start.World.Services.Get<PlayerLeaderboards>();
            leaderboards.Submit(HighScore, 5000);
            loaded = await leaderboards.Load(HighScore, LeaderboardScope.AroundPlayer, 5);
            today = await leaderboards.Load(HighScore, LeaderboardScope.AroundPlayer, 5, LeaderboardSpan.Today);
        }));
        Play(playing);
        Assert.Equal(loaded?.Entries, today?.Entries);
        Assert.Equal(loaded?.Player, today?.Player);
        Assert.Empty(_world.TakeEditorWindowsToShow());
        Assert.True(_world.Services.Get<PlayerLeaderboards>().CanShow);
        _world.Services.Get<PlayerLeaderboards>().Show(HighScore);
        Assert.Equal(TestLeaderboards.WindowPath, Assert.Single(_world.TakeEditorWindowsToShow()).Path);

        PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
        Assert.Equal("Test Leaderboards", leaderboards.Service);
        Assert.Empty(real.Calls);
        Assert.Null(loaded?.Failure);
        Assert.Equal(5, loaded?.Entries.Count);
        Assert.Equal(5000, loaded?.Player?.Score);
        Assert.True(File.Exists(Path.Combine(_project, "cache", TestLeaderboards.FileName)));
        Assert.Equal(5000, _world.Services.Get<TestLeaderboards>().BestOf(_world.Settings<LeaderboardsSettings>().Of(HighScore)!));
    }

    /// <summary>
    /// A build keeps its leaderboards in the first service given that runs where it does, which is sent the best the
    /// game submitted as its plugins built as soon as it is picked; one where none runs keeps them nowhere.
    /// </summary>
    [Fact]
    public void ABuildKeepsThemInTheFirstServiceThatRunsThere()
    {
        _world.Application.Start(new PlayerSettings(), "Racer", inEditor: false);
        var away = new FakeService("Away") { RunsHere = false };
        var here = new FakeService("Here");
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new LeaderboardsPlugin());
            playing.AddPlugin(new Giving(away));
            playing.AddPlugin(new Giving(here));
            playing.AddPlugin(new Submitting(HighScore, 300));
            playing.AddPlugin(new Submitting(HighScore, 200));
            Play(playing);

            Assert.Equal("Here", _world.Services.Get<PlayerLeaderboards>().Service);
            Assert.Equal(["submit High Score 300"], here.Calls);
            Assert.Empty(away.Calls);
        }

        LogReader log = LogReader.FromNow();
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new LeaderboardsPlugin());
            Play(playing);

            PlayerLeaderboards leaderboards = _world.Services.Get<PlayerLeaderboards>();
            Assert.Null(leaderboards.Service);
            leaderboards.Submit(HighScore, 100);
        }

        Assert.Equal(["no leaderboard service runs where the game does, so its scores are kept nowhere"], LeaderboardsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>
    /// The list gives the game keys, Leaderboards, by each one's name; each leaderboard needs a name that is a key
    /// and an ID no other has.
    /// </summary>
    [Fact]
    public void TheListGivesKeysAndChecksItsLeaderboards()
    {
        Assert.Equal(
            [("leaderboards", "Leaderboards", "Name", "Leaderboards", typeof(LeaderboardKey))],
            typeof(LeaderboardsSettings).Assembly.GetCustomAttributes(typeof(SettingsKeysAttribute), false).Cast<SettingsKeysAttribute>()
                .Select(keys => (keys.File, keys.List, keys.KeyName, keys.Name, keys.Key)));
        Assert.Empty(_world.CheckSettings("leaderboards"));
        LeaderboardDefinition bestTime = _world.Settings<LeaderboardsSettings>().Of(new LeaderboardKey("BestTime"))!;
        Assert.Equal((LeaderboardOrder.LowerIsBetter, LeaderboardFormat.Milliseconds), (bestTime.Order, bestTime.Format));

        _world.UseSettings("leaderboards", """
            {"abyssSettings": 1, "fields": {"Leaderboards": [
                {"Name": "HighScore", "Id": ""},
                {"Name": "1st", "Id": "Best Time"},
                {"Name": "BestTime", "Id": "Best Time"}]}}
            """);
        Assert.Equal(
            [
                ("Leaderboards/0/Id", "Required."),
                ("Leaderboards/1/Id", "Another item has \"Best Time\" too."),
                ("Leaderboards/1/Name", "A key's name is letters, digits and _, not starting with a digit."),
                ("Leaderboards/2/Id", "Another item has \"Best Time\" too."),
            ],
            _world.CheckSettings("leaderboards").Select(problem => (problem.Path, problem.Message)).Order());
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
    private sealed class Giving(ILeaderboardService service) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<PlayerLeaderboards>().AddService(service);
    }

    /// <summary>A game that submits <paramref name="score"/> as its plugin builds, before the service is picked.</summary>
    private sealed class Submitting(LeaderboardKey board, long score) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<PlayerLeaderboards>().Submit(board, score);
    }

    /// <summary>A game's plugin whose BeforeFirstScene is <paramref name="start"/>.</summary>
    private sealed class AtStart(Func<GameStart, Task> start) : IPlugin
    {
        public void Build(Schedule schedule)
        {
        }

        public Task BeforeFirstScene(GameStart start1) => start(start1);
    }
}
