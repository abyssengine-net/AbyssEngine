using System.Numerics;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Ads.Tests;

/// <summary>
/// The editor's Test Ads, as the game's ads come from it: each full-screen ad answered in its window or over the Game
/// view, No Fill and Show Without Asking, a consent form asked once and kept in the project's cache, a stand-in banner
/// drawn at its edge and its place told to the game, and what the game showed let go of as it stops.
/// </summary>
[Collection(AdsLog.Name)]
public sealed class TestAdsTests : IDisposable
{
    private static readonly AdSlotKey Banner = new("Banner");
    private static readonly AdSlotKey TopBanner = new("TopBanner");
    private static readonly AdSlotKey Between = new("Between");
    private static readonly AdSlotKey ExtraLife = new("ExtraLife");

    private static readonly Vector2 Phone = new(360f, 800f);
    private static readonly SafeArea Notched = new(40f, 0f, 30f, 0f);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"abyss-test-ads-{Guid.NewGuid():N}");
    private readonly Pump _engine = new();
    private readonly FakeHost _host = new();
    private readonly List<CancellationTokenSource> _plays = [];
    private int _shown;

    public void Dispose()
    {
        foreach (CancellationTokenSource play in _plays)
        {
            play.Cancel();
            play.Dispose();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private string File => Path.Combine(_folder, "cache", TestAds.FileName);

    /// <summary>
    /// A full-screen ad the game shows waits for an answer in the Test Ads window, which it shows: Watched rewards a
    /// rewarded slot's, Closed Early doesn't, and Failed fails it; each is loaded again after.
    /// </summary>
    [Fact]
    public async Task AFullScreenAdIsAnsweredInItsWindow()
    {
        TestAds test = Made();
        Ads ads = Play(test);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));
        Assert.Equal([Between, ExtraLife], test.Loaded.OrderBy(slot => slot.Name, StringComparer.Ordinal));

        Assert.Equal(new AdResult(AdOutcome.Rewarded), await Answered(test, ads, ExtraLife, "Watched"));
        Assert.Equal(1, _shown);
        Assert.Equal(new AdResult(AdOutcome.Shown), await Answered(test, ads, ExtraLife, "Closed Early"));
        Assert.Equal(new AdResult(AdOutcome.Shown), await Answered(test, ads, Between, "Watched"));
        Assert.Equal(
            new AdResult(AdOutcome.Failed, new AdFailure(AdError.ShowFailed, "Test Ads failed to show it, as it was answered.")),
            await Answered(test, ads, Between, "Failed"));
        Assert.Equal(4, _shown);
    }

    /// <summary>
    /// A full-screen ad covers the whole Game view, saying what it is, with the buttons that answer it above the safe
    /// area's bottom; pressing one answers it, and nothing is drawn once it is.
    /// </summary>
    [Fact]
    public async Task AFullScreenAdIsAnsweredOverTheGameView()
    {
        TestAds test = Made();
        Ads ads = Play(test);
        _engine.Until(() => ads.IsReady(ExtraLife));
        Task<AdResult> showing = _engine.Within(() => ads.Show(ExtraLife));

        var looking = new Drawing(Phone);
        TestAdsOverlay.Draw(looking, test, Notched);
        Assert.True(looking.Covered);
        Assert.Contains("text Test Rewarded Ad\nExtraLife", looking.Drew);
        Assert.Equal(["Watched##test-ads", "Closed Early##test-ads", "Failed##test-ads"], looking.Buttons.Keys);
        Assert.All(looking.Buttons.Values, button => Assert.True(
            button.At.X >= 0f && button.At.X + button.Size.X <= Phone.X && button.At.Y >= 0f && button.At.Y + button.Size.Y <= Phone.Y - Notched.Bottom,
            $"{button} is off the screen, or under its safe area"));
        Assert.False(showing.IsCompleted);

        TestAdsOverlay.Draw(new Drawing(Phone, "Closed Early##test-ads"), test, Notched);
        Assert.Equal(new AdResult(AdOutcome.Shown), await _engine.Until(showing));
        var after = new Drawing(Phone);
        TestAdsOverlay.Draw(after, test, Notched);
        Assert.False(after.Covered);
        Assert.Empty(after.Drew);
    }

    /// <summary>Show Without Asking watches each full-screen ad at once, neither the window nor the Game view asked.</summary>
    [Fact]
    public async Task ShowWithoutAskingWatchesAtOnce()
    {
        TestAds test = Made();
        test.ShowWithoutAsking = true;
        Ads ads = Play(test);
        _engine.Until(() => ads.IsReady(ExtraLife));

        Assert.Equal(new AdResult(AdOutcome.Rewarded), await _engine.Until(_engine.Within(() => ads.Show(ExtraLife))));
        Assert.Null(test.Showing);
        Assert.Equal(0, _shown);
    }

    /// <summary>No Fill gives no ad: nothing is ready, the log says why once a slot, and no banner shows.</summary>
    [Fact]
    public async Task NoFillGivesNothing()
    {
        LogReader log = LogReader.FromNow();
        TestAds test = Made();
        test.NoFill = true;
        Ads ads = Play(test);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => _host.Waited.Count == 3);

        Assert.False(ads.IsReady(Between));
        Assert.Equal(AdOutcome.NotReady, (await _engine.Until(_engine.Within(() => ads.Show(Between)))).Outcome);
        Assert.Null(test.Banner);
        Assert.Empty(test.Loaded);
        Assert.Equal(
            [
                "No ad could be loaded for Between from Test Ads, so it isn't ready, and is tried again: NoFill: Test Ads has no ad to give, as No Fill says.",
                "No ad could be loaded for ExtraLife from Test Ads, so it isn't ready, and is tried again: NoFill: Test Ads has no ad to give, as No Fill says.",
                "No banner could be shown for Banner from Test Ads, and it is tried again: NoFill: Test Ads has no ad to give, as No Fill says.",
            ],
            AdsLog.Said(log, LogSeverity.Warning).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// With Consent Required the form is asked as the game starts, and nothing loads before it is answered; the
    /// answer is kept, so the next Play and the next editor ask nothing, and privacy options ask it again.
    /// </summary>
    [Fact]
    public async Task ConsentIsAskedOnceAndKept()
    {
        TestAds test = Made();
        test.ConsentRequired = true;
        Ads ads = Play(test);
        _engine.Settle();
        Assert.NotNull(test.Form);
        Assert.Equal(1, _shown);
        Assert.Empty(test.Loaded);
        Assert.False(ads.PrivacyOptionsNeeded);

        var window = new Pressing("Consent");
        TestAdsWindow.Draw(window, test);
        Assert.Contains("heading Consent Form", window.Said);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));
        Assert.Null(test.Form);
        Assert.Equal(TestConsent.Consented, test.Consent);
        Assert.True(ads.PrivacyOptionsNeeded);
        Assert.Equal("Consented", Read().GetProperty("consent").GetString());

        Ads next = Play(test);
        _engine.Until(() => next.IsReady(Between));
        Assert.Null(test.Form);
        Assert.Equal(1, _shown);

        TestAds reopened = Made();
        Assert.Equal(TestConsent.Consented, reopened.Consent);
        Ads third = Play(reopened);
        Task privacy = _engine.Within(() => third.ShowPrivacyOptions());
        _engine.Until(() => reopened.Form is not null);
        var looking = new Drawing(Phone, "Do Not Consent##test-ads");
        TestAdsOverlay.Draw(looking, reopened, Notched);
        Assert.True(looking.Covered);
        Assert.Contains("text Test Consent Form", looking.Drew);
        await _engine.Until(privacy);
        Assert.Equal(TestConsent.Refused, reopened.Consent);

        var forget = new Pressing("Forget Consent");
        TestAdsWindow.Draw(forget, reopened);
        Assert.Contains("row Did Not Consent Check", forget.Said);
        Assert.Equal(TestConsent.NotAsked, reopened.Consent);
        Assert.Equal("NotAsked", Read().GetProperty("consent").GetString());
    }

    /// <summary>
    /// The banner is drawn across the safe area's width at its edge, at about a real one's height, saying it is made
    /// for children where the game is; the game is told what it covers, and nothing once it is hidden.
    /// </summary>
    [Fact]
    public void TheBannerIsDrawnAtItsEdgeAndToldToTheGame()
    {
        TestAds test = Made();
        Ads ads = Play(test, forChildren: true);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => test.Banner is not null);

        var bottom = new Drawing(Phone);
        TestAdsOverlay.Draw(bottom, test, Notched);
        Assert.Equal((new Vector2(0f, 714f), new Vector2(360f, 56f)), (bottom.Rects[0].At, bottom.Rects[0].Size));
        Assert.Contains("text Test Ad: Banner, for children", bottom.Drew);
        Assert.False(bottom.Covered);
        _engine.Until(() => ads.BannerArea == new SafeArea(0f, 0f, 86f, 0f));

        _engine.Within(() => ads.ShowBanner(TopBanner));
        _engine.Until(() => test.Banner?.Key == TopBanner);
        var top = new Drawing(Phone);
        TestAdsOverlay.Draw(top, test, Notched with { Left = 20f, Right = 10f });
        Assert.Equal((new Vector2(20f, 40f), new Vector2(330f, 52f)), (top.Rects[0].At, top.Rects[0].Size));
        _engine.Until(() => ads.BannerArea == new SafeArea(92f, 0f, 0f, 0f));

        _engine.Within(ads.HideBanner);
        var hidden = new Drawing(Phone);
        TestAdsOverlay.Draw(hidden, test, Notched);
        Assert.Empty(hidden.Drew);
        _engine.Settle();
        Assert.Equal(SafeArea.None, ads.BannerArea);
    }

    /// <summary>
    /// A banner is about as tall as an adaptive one of its width - as 320 by 50 is, from 50 to 90 - and no more than
    /// 15% of the screen's height, but never under 50.
    /// </summary>
    [Theory]
    [InlineData(360f, 800f, 56f)]
    [InlineData(200f, 800f, 50f)]
    [InlineData(1280f, 720f, 90f)]
    [InlineData(800f, 400f, 60f)]
    [InlineData(800f, 300f, 50f)]
    public void ABannerIsAsTallAsARealOne(float wide, float high, float tall) => Assert.Equal(tall, TestAds.BannerHeight(wide, high));

    /// <summary>What the banner covers is told only where it changed, as it is drawn at every frame, and as nothing once hidden.</summary>
    [Fact]
    public async Task TheBannerIsToldOnlyWhereItMoved()
    {
        TestAds test = Made();
        var told = new Telling();
        using var play = new CancellationTokenSource();
        var slot = new AdNetworkSlot(Banner, AdKind.Banner, BannerEdge.Bottom);
        await test.Start(new AdNetworkSetup([slot], MadeForChildren: false), told, play.Token);
        await test.ShowBanner(slot, play.Token);

        test.BannerPlace(Phone, SafeArea.None);
        test.BannerPlace(Phone, SafeArea.None);
        test.BannerPlace(new Vector2(800f, 360f), SafeArea.None);
        test.HideBanner();
        test.HideBanner();
        Assert.Null(test.BannerPlace(Phone, SafeArea.None));

        Assert.Equal([new SafeArea(0f, 0f, 56f, 0f), new SafeArea(0f, 0f, 54f, 0f), SafeArea.None], told.Told);
    }

    /// <summary>As the game stops, what it showed goes: the banner, what was loaded, and a full-screen ad waiting for an answer.</summary>
    [Fact]
    public async Task StoppingLetsGoOfWhatTheGameShowed()
    {
        TestAds test = Made();
        Ads ads = Play(test);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => ads.IsReady(Between) && test.Banner is not null);
        Task<AdResult> showing = _engine.Within(() => ads.Show(Between));
        Assert.NotNull(test.Showing);
        Assert.True(test.Playing);

        await _plays[^1].CancelAsync();
        _engine.Until(() => test.Showing is null);
        Assert.Null(test.Banner);
        Assert.Empty(test.Loaded);
        Assert.False(test.Playing);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _engine.Until(showing));
    }

    /// <summary>
    /// What its window sets is kept in the project's cache, and read by the next editor; a file it can't read is said
    /// in the log, and it starts as new.
    /// </summary>
    [Fact]
    public void WhatItIsSetToIsKept()
    {
        TestAds test = Made();
        TestAdsWindow.Draw(new Pressing("No Fill"), test);
        TestAdsWindow.Draw(new Pressing("Show Without Asking"), test);
        TestAdsWindow.Draw(new Pressing("Consent Required"), test);
        JsonElement kept = Read();
        Assert.Equal(1, kept.GetProperty("abyssTestAds").GetInt32());
        Assert.True(kept.GetProperty("noFill").GetBoolean());

        TestAds next = Made();
        Assert.True(next.NoFill);
        Assert.True(next.ShowWithoutAsking);
        Assert.True(next.ConsentRequired);
        Assert.Equal(TestConsent.NotAsked, next.Consent);
        var window = new Pressing();
        TestAdsWindow.Draw(window, next);
        Assert.Equal(
            ["toggle No Fill True", "toggle Show Without Asking True", "toggle Consent Required True", "heading Consent", "row Not Asked Info"],
            window.Said);

        System.IO.File.WriteAllText(File, "{ not json");
        LogReader log = LogReader.FromNow();
        TestAds broken = Made();
        Assert.False(broken.NoFill);
        Assert.StartsWith($"What Test Ads is set to could not be read from {File}, so it starts as new: ", Assert.Single(AdsLog.Said(log, LogSeverity.Warning)), StringComparison.Ordinal);
    }

    /// <summary>Its window lists what is loaded as the game plays, and the banner shown; nothing of it before.</summary>
    [Fact]
    public void ItsWindowListsWhatIsLoaded()
    {
        TestAds test = Made();
        var before = new Pressing();
        TestAdsWindow.Draw(before, test);
        Assert.DoesNotContain("heading Loaded", before.Said);

        Ads ads = Play(test);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife) && test.Banner is not null);
        var window = new Pressing();
        TestAdsWindow.Draw(window, test);
        Assert.Equal(
            ["heading Loaded", "row Between##loaded Check", "row ExtraLife##loaded Check", "row Banner, shown##banner Check"],
            window.Said.SkipWhile(said => said != "heading Loaded"));
    }

    private TestAds Made() => new(() => File, () => _shown++);

    /// <summary>Plays the game with Test Ads, as the editor does, stopping the play before.</summary>
    private Ads Play(TestAds test, bool forChildren = false)
    {
        if (_plays.Count > 0)
        {
            _plays[^1].Cancel();
            _engine.Settle();
        }

        var play = new CancellationTokenSource();
        _plays.Add(play);
        var ads = new Ads(
            new AdsSettings
            {
                Slots =
                [
                    new() { Name = "Banner", Kind = AdKind.Banner },
                    new() { Name = "TopBanner", Kind = AdKind.Banner, Edge = BannerEdge.Top },
                    new() { Name = "Between", Kind = AdKind.Interstitial },
                    new() { Name = "ExtraLife", Kind = AdKind.Rewarded },
                ],
                MadeForChildren = forChildren,
            },
            _host);
        _ = _engine.Within(() => ads.Start(test, play.Token));
        _engine.Drain();
        return ads;
    }

    /// <summary>Shows <paramref name="slot"/>'s ad, answering it with the window's <paramref name="button"/>, and waits for it to load again.</summary>
    private async Task<AdResult> Answered(TestAds test, Ads ads, AdSlotKey slot, string button)
    {
        Task<AdResult> showing = _engine.Within(() => ads.Show(slot));
        Assert.Equal(slot, test.Showing?.Slot.Key);
        var window = new Pressing(button);
        TestAdsWindow.Draw(window, test);
        Assert.Contains($"heading Showing {slot}", window.Said);
        AdResult answered = await _engine.Until(showing);
        Assert.Null(test.Showing);
        _engine.Until(() => ads.IsReady(slot));
        return answered;
    }

    private JsonElement Read()
    {
        using var document = JsonDocument.Parse(System.IO.File.ReadAllText(File));
        return document.RootElement.Clone();
    }

    /// <summary>What the game is told, in order.</summary>
    private sealed class Telling : IAdNetworkEvents
    {
        public List<SafeArea> Told { get; } = [];

        public void BannerMoved(SafeArea covered) => Told.Add(covered);
    }
}
