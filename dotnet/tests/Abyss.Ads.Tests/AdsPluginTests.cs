using System.Numerics;
using Abyss.Core;

namespace Abyss.Ads.Tests;

/// <summary>
/// The package in a world, as the editor and a built game run it: in the editor the game's ads come from Test Ads,
/// whose window is shown for each and whose drawing over the Game view answers it; a build shows them from the first
/// network a package gave that runs where it does, and none where none does; and Project Settings > Ads gives the
/// game keys and checks its slots.
/// </summary>
[Collection(AdsLog.Name)]
public sealed class AdsPluginTests : IDisposable
{
    private static readonly AdSlotKey Between = new("Between");

    private readonly string _project = Path.Combine(Path.GetTempPath(), $"abyss-ads-{Guid.NewGuid():N}");
    private readonly World _world;

    public AdsPluginTests()
    {
        Directory.CreateDirectory(Path.Combine(_project, "assets"));
        _world = World.Create();
        _world.SceneLoader.Database = AssetDatabase.Open(Path.Combine(_project, "assets"));
        AdsSettings.Register(_world);
        Assert.Empty(_world.UseSettings("ads", """
            {"abyssSettings": 1, "fields": {"Slots": [{"Name": "Bottom", "Kind": "Banner"}, {"Name": "Between", "Kind": "Interstitial"}, {"Name": "ExtraLife", "Kind": "Rewarded"}]}}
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
    /// Playing in the editor, the game's ads come from Test Ads, though a network's package gave one that runs there:
    /// a full-screen ad asks for the Test Ads window, covers the Game view, and is answered there; its banner, drawn
    /// inside the device's safe area, grows the game's by its height, and hidden lets it go. What it is set to is kept
    /// in the project's cache.
    /// </summary>
    [Fact]
    public async Task InTheEditorTestAdsShowsThem()
    {
        _world.Application.Start(new PlayerSettings(), "Runner", inEditor: true);
        using var editor = new Schedule(_world);
        editor.AddPlugin(new TestAdsPlugin());
        var real = new FakeNetwork("Real");
        using var playing = new Schedule(_world);
        playing.AddPlugin(new AdsPlugin());
        playing.AddPlugin(new Giving(real));
        Play(playing);

        Ads ads = _world.Services.Get<Ads>();
        Assert.Equal("Test Ads", ads.Network);
        Step(() => ads.IsReady(Between));
        Assert.Empty(real.Calls);
        GameViewOverlayItem overlay = Assert.Single(_world.GameViewOverlays);
        Assert.Equal(typeof(TestAdsPlugin), overlay.Plugin);

        Task<AdResult> showing = Task.Run(() => ads.Show(Between));
        List<EditorWindowItem> shown = [];
        Step(() =>
        {
            shown.AddRange(_world.TakeEditorWindowsToShow());
            return shown.Count > 0;
        });
        Assert.Equal((typeof(TestAdsPlugin), TestAds.WindowPath), (Assert.Single(shown).Plugin, shown[0].Path));
        Assert.True(ads.FullScreen);
        var looking = new Drawing(new Vector2(390f, 844f), "Watched##test-ads");
        _world.DrawGameViewOverlays(looking);
        Assert.True(looking.Covered);
        Step(() => showing.IsCompleted);

        Assert.Equal(new AdResult(AdOutcome.Shown), await showing);
        Assert.False(ads.FullScreen);

        // 390 points across: a banner 61 high, which the safe area keeps clear of, drawn where it was.
        ads.ShowBanner(new AdSlotKey("Bottom"));
        Step(() => _world.Services.Get<TestAds>().Banner is not null);
        var phone = new Drawing(new Vector2(390f, 844f));
        _world.DrawGameViewOverlays(phone);
        Step(() => _world.Display.SafeArea == new SafeArea(0f, 0f, 61f, 0f));
        Assert.Equal(SafeArea.None, _world.Display.DeviceSafeArea);
        var again = new Drawing(new Vector2(390f, 844f));
        _world.DrawGameViewOverlays(again);
        Assert.Equal(phone.Rects[0], again.Rects[0]);
        ads.HideBanner();
        Assert.Equal(SafeArea.None, _world.Display.SafeArea);

        _world.Services.Get<TestAds>().NoFill = true;
        Assert.True(File.Exists(Path.Combine(_project, "cache", TestAds.FileName)));
    }

    /// <summary>
    /// A build shows its ads from the first network given that runs where it does; one where none runs shows none,
    /// and says so.
    /// </summary>
    [Fact]
    public void ABuildShowsThemFromTheFirstNetworkThatRunsThere()
    {
        _world.Application.Start(new PlayerSettings(), "Runner", inEditor: false);
        var away = new FakeNetwork("Away") { RunsHere = false };
        var here = new FakeNetwork("Here");
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AdsPlugin());
            playing.AddPlugin(new Giving(away));
            playing.AddPlugin(new Giving(here));
            Play(playing);

            Ads ads = _world.Services.Get<Ads>();
            Assert.Equal("Here", ads.Network);
            Step(() => ads.IsReady(Between));
            Assert.Empty(away.Calls);
            Assert.Empty(_world.GameViewOverlays);
        }

        LogReader log = LogReader.FromNow();
        using (var playing = new Schedule(_world))
        {
            playing.AddPlugin(new AdsPlugin());
            playing.AddPlugin(new Giving(away));
            Play(playing);
            Assert.Null(_world.Services.Get<Ads>().Network);
        }

        Assert.Equal(
            ["No ad network runs where the game does: no network's package in the game is for this platform. No ad is shown."],
            AdsLog.Said(log, LogSeverity.Info));
    }

    /// <summary>The list gives the game keys, AdSlots, by each slot's name, which must be a key and no other slot's.</summary>
    [Fact]
    public void TheListGivesKeysAndChecksItsSlots()
    {
        Assert.Equal(
            [("ads", "Slots", "Name", "AdSlots", typeof(AdSlotKey))],
            typeof(AdsSettings).Assembly.GetCustomAttributes(typeof(SettingsKeysAttribute), false).Cast<SettingsKeysAttribute>()
                .Select(keys => (keys.File, keys.List, keys.KeyName, keys.Name, keys.Key)));
        Assert.Empty(_world.CheckSettings("ads"));
        AdsSettings settings = _world.Settings<AdsSettings>();
        Assert.Equal(AdKind.Rewarded, settings.Of(new AdSlotKey("ExtraLife"))?.Kind);
        Assert.True(settings.AskConsentAtStart);
        Assert.False(settings.MadeForChildren);

        _world.UseSettings("ads", """
            {"abyssSettings": 1, "fields": {"Slots": [{"Name": "1st"}, {"Name": "Between"}, {"Name": "Between", "Kind": "Rewarded"}]}}
            """);
        Assert.Equal(
            [
                ("Slots/0/Name", "A key's name is letters, digits and _, not starting with a digit."),
                ("Slots/1/Name", "Another item has \"Between\" too."),
                ("Slots/2/Name", "Another item has \"Between\" too."),
            ],
            _world.CheckSettings("ads").Select(problem => (problem.Path, problem.Message)).Order());
    }

    /// <summary>Starts the game as the player and the editor do: every plugin's BeforeFirstScene, then Started.</summary>
    private void Play(Schedule playing)
    {
        Task starting = playing.Begin(null, inEditor: _world.Application.InEditor, out _);
        Step(() => starting.IsCompleted);
        playing.Started();
    }

    /// <summary>Steps the world, which runs what was posted to the engine thread, until <paramref name="done"/>.</summary>
    private void Step(Func<bool> done)
    {
        for (int frame = 0; frame < 600 && !done(); frame++)
        {
            _world.StepAsync(1f / 60f);
            Thread.Sleep(1);
        }

        Assert.True(done(), "it never happened");
    }

    /// <summary>A network's package: gives <paramref name="network"/> as it builds.</summary>
    private sealed class Giving(IAdNetwork network) : IPlugin
    {
        public void Build(Schedule schedule) => schedule.World.Services.Get<Ads>().AddNetwork(network);
    }
}
