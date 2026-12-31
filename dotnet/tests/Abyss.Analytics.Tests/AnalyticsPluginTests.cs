using System.Reflection;
using Abyss.Analytics.GameAnalytics;
using Abyss.Core;

namespace Abyss.Analytics.Tests;

/// <summary>
/// The packages in a world, as a game runs them: Analytics' plugin makes the service a service's
/// package adds itself to, starts the session as the game starts, follows the game to the background
/// and back, and ends the session as it stops, keeping what it must in the player's data; and Project
/// Settings > Analytics > GameAnalytics checks its keys beside each.
/// </summary>
public sealed class AnalyticsPluginTests : IDisposable
{
    private readonly string _project = Path.Combine(Path.GetTempPath(), $"abyss-analytics-{Guid.NewGuid():N}");
    private readonly World _world;

    public AnalyticsPluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_project, "assets"));
        _world = World.Create();
        _world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_project, "assets"));
        AnalyticsSettings.Register(_world);
        GameAnalyticsSettings.Register(_world);
        _world.Preferences.UseFolder(Path.Combine(_project, "cache", "preferences"));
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
    /// A service's package adds itself as its plugin builds; what the game sends before it starts is
    /// sent in the first session; going to the background has the service send what it keeps, coming
    /// straight back keeps the session; and stopping ends it, the player's data keeping what Analytics
    /// keeps.
    /// </summary>
    [Fact]
    public void TheGameSendsThroughThePluginFromItsStartToItsStop()
    {
        Assert.Empty(_world.UseSettings("analytics", """{"abyssSettings": 1, "fields": {"WaitForConsent": false}}"""));
        _world.Application.Start(new PlayerSettings(), "Game", inEditor: false);
        var service = new FakeService();
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AnalyticsPlugin());
        playing.AddPlugin(new Adds(service));
        Analytics analytics = _world.Services.Get<Analytics>();
        analytics.Send(new BossDefeated("Wyrm", 1, Flawless: true));
        Assert.Empty(service.Told);

        Play(playing);
        Assert.Equal(["started 1", "boss_defeated in 1"], service.Told);
        Assert.Equal(["Fake"], analytics.Services);

        Follow(inBackground: true);
        Follow(inBackground: false);
        playing.Stop();

        Assert.Equal(["started 1", "boss_defeated in 1", "flush"], service.Told.Take(3));
        Assert.StartsWith("ended 1 after ", service.Told[3], StringComparison.Ordinal);
        Assert.Equal("flush", service.Told[4]);
        Assert.Equal(5, service.Told.Count);
        Assert.True(File.Exists(Path.Combine(_project, "cache", "preferences", "packages", "abyss.analytics", "state.json")));
    }

    /// <summary>The keys are checked beside each as GameAnalytics makes them: a game key of 32 letters and digits, a secret key of 40, one platform each.</summary>
    [Fact]
    public void GameAnalyticsKeysAreCheckedBesideEach()
    {
        Assert.Empty(_world.CheckSettings("analytics-gameanalytics"));
        Assert.Empty(_world.UseSettings("analytics-gameanalytics", """
            {"abyssSettings": 1, "fields": {"Keys": [
                {"Platform": "Windows", "GameKey": "0123456789abcdef0123456789abcdef", "SecretKey": "0123456789abcdef0123456789abcdef01234567"},
                {"Platform": "Android", "GameKey": "short", "SecretKey": "0123456789abcdef0123456789abcdef0123456-"},
                {"Platform": "Android", "GameKey": "", "SecretKey": "0123456789abcdef0123456789abcdef01234567"}]}}
            """));

        IReadOnlyList<SettingsProblem> problems = _world.CheckSettings("analytics-gameanalytics");
        Assert.Equal(
            [
                ("Keys/1/GameKey", "A game key is 32 letters and digits."),
                ("Keys/1/Platform", "Another item has \"Android\" too."),
                ("Keys/1/SecretKey", "A secret key is 40 letters and digits."),
                ("Keys/2/GameKey", "Required."),
                ("Keys/2/Platform", "Another item has \"Android\" too."),
            ],
            problems.Select(problem => (problem.Path, problem.Message)).Order());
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

    /// <summary>The game goes to the background or comes back, as the player's frame tells the application.</summary>
    private void Follow(bool inBackground) =>
        _world.Application.GetType().GetMethod("Follow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_world.Application, [inBackground]);

    /// <summary>A service's package's plugin: it adds its service as it builds.</summary>
    private sealed class Adds(IAnalyticsService service) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<Analytics>().AddService(service);
    }
}
