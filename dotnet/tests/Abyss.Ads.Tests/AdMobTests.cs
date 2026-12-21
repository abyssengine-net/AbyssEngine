using Abyss.Ads.AdMob;
using Abyss.Core;

namespace Abyss.Ads.Tests;

/// <summary>
/// AdMob as the network of Ads, against a stand-in for the package's Java: Google's demo ad units while Test Ads is
/// on, which a built game says in its log, and the game's own once it is off; AdMob's answers as the outcomes and
/// failures the game reads; the player's consent as Google's platform keeps it; the banner's place told to the game;
/// and Project Settings > Ads > AdMob refusing IDs AdMob doesn't write, and demo ones once Test Ads is off.
/// </summary>
[Collection(AdsLog.Name)]
public sealed class AdMobTests : IDisposable
{
    private const string OwnApp = "ca-app-pub-1234567890123456~1234567890";
    private const string OwnBetween = "ca-app-pub-1234567890123456/1111111111";
    private const string OwnBanner = "ca-app-pub-1234567890123456/2222222222";

    private static readonly AdSlotKey Banner = new("Banner");
    private static readonly AdSlotKey Between = new("Between");
    private static readonly AdSlotKey ExtraLife = new("ExtraLife");

    private readonly Pump _engine = new();
    private readonly FakeHost _host = new();
    private readonly FakeAdMob _java = new();
    private readonly CancellationTokenSource _stopping = new();

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    /// <summary>
    /// With Test Ads on, as it starts, AdMob is started with Google's demo app ID, and every slot shows Google's demo
    /// ad unit of its kind; a built game says in its log that it shows test ads.
    /// </summary>
    [Fact]
    public async Task TestAdsShowsGooglesDemoAdUnitsAndSaysSo()
    {
        LogReader log = LogReader.FromNow();
        Ads ads = Started(new AdMobSettings());
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));

        Assert.Equal([$"start {AdMobIds.DemoAppId} False", "consent"], _java.Calls.Take(2));
        Assert.Contains($"load Between False {AdMobIds.DemoInterstitial}", _java.Calls);
        Assert.Contains($"load ExtraLife True {AdMobIds.DemoRewarded}", _java.Calls);
        Assert.Contains(AdsLog.Said(log, LogSeverity.Warning), said => said.Contains("Test Ads is on in Project Settings > Ads > AdMob", StringComparison.Ordinal));

        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => _java.Calls.Contains($"banner {AdMobIds.DemoBanner} False"));
        _java.Shown = new AdMobShown("rewarded", "", "");
        Assert.True((await _engine.Until(_engine.Within(() => ads.Show(ExtraLife)))).Rewarded);
    }

    /// <summary>
    /// With Test Ads off, each slot shows the ad unit Project Settings > Ads > AdMob gives it, with the game's own app
    /// ID, and nothing is said of test ads; a slot it gives none is never asked of AdMob, and the log says why.
    /// </summary>
    [Fact]
    public void ItsOwnAdUnitsShowOnceTestAdsIsOff()
    {
        LogReader log = LogReader.FromNow();
        var settings = new AdMobSettings
        {
            TestAds = false,
            AndroidAppId = OwnApp,
            Slots = [new AdMobSlot { Slot = Between, AndroidAdUnitId = OwnBetween }, new AdMobSlot { Slot = Banner, AndroidAdUnitId = OwnBanner }],
        };
        Ads ads = Started(settings);
        _engine.Until(() => ads.IsReady(Between));
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => _java.Calls.Contains($"banner {OwnBanner} False"));

        Assert.Equal($"start {OwnApp} False", _java.Calls[0]);
        Assert.Contains($"load Between False {OwnBetween}", _java.Calls);
        Assert.DoesNotContain(_java.Calls, call => call.StartsWith("load ExtraLife", StringComparison.Ordinal));
        Assert.False(ads.IsReady(ExtraLife));
        List<string> warned = AdsLog.Said(log, LogSeverity.Warning);
        Assert.DoesNotContain(warned, said => said.Contains("Test Ads", StringComparison.Ordinal));
        Assert.Contains(warned, said => said.Contains("ExtraLife has no ad unit for Android in Project Settings > Ads > AdMob", StringComparison.Ordinal));
    }

    /// <summary>
    /// What AdMob answers is what the game reads: no ad to give and no connection each their own failure, as trying
    /// again later can work, and anything else what AdMob said of it; a shown ad, a rewarded one, none held, and one
    /// that failed to show.
    /// </summary>
    [Fact]
    public async Task AdMobsAnswersAreTheGamesOutcomes()
    {
        AdMobNetwork network = Network(new AdMobSettings());
        await network.Start(Setup(), new Moves(), _stopping.Token);
        var between = new AdNetworkSlot(Between, AdKind.Interstitial, BannerEdge.Bottom);

        Assert.Null(await LoadAnswered(network, between, ""));
        Assert.Equal(new AdFailure(AdError.NoFill, "No ad to show. (NO_FILL)"), await LoadAnswered(network, between, "NO_FILL", "No ad to show."));
        foreach (string offline in new[] { "NETWORK_ERROR", "TIMEOUT", "INTERNET_ERROR", "TIME_OUT" })
        {
            Assert.Equal(AdError.NotConnected, (await LoadAnswered(network, between, offline, "Offline."))?.Error);
        }

        Assert.Equal(new AdFailure(AdError.Other, "Invalid ad unit. (INVALID_REQUEST)"), await LoadAnswered(network, between, "INVALID_REQUEST", "Invalid ad unit."));
        Assert.Equal(new AdFailure(AdError.Other, "NOT_STARTED"), await LoadAnswered(network, between, "NOT_STARTED", ""));

        Assert.Equal(new AdResult(AdOutcome.Shown), await ShowAnswered(network, between, new AdMobShown("shown", "", "")));
        Assert.Equal(new AdResult(AdOutcome.Rewarded), await ShowAnswered(network, between, new AdMobShown("rewarded", "", "")));
        Assert.Equal(new AdResult(AdOutcome.NotReady), await ShowAnswered(network, between, new AdMobShown("notReady", "", "")));
        Assert.Equal(
            new AdResult(AdOutcome.Failed, new AdFailure(AdError.ShowFailed, "The app is in the background. (APP_NOT_FOREGROUND)")),
            await ShowAnswered(network, between, new AdMobShown("failed", "APP_NOT_FOREGROUND", "The app is in the background.")));
    }

    /// <summary>
    /// The player's consent is as Google's platform keeps it: ads may be asked for at start where it was answered
    /// before, the form's outcome is not needed or answered as the platform says, and whether Privacy Options is
    /// needed follows each answer; a form that couldn't be shown is not asked, and the log says why.
    /// </summary>
    [Fact]
    public async Task ConsentIsAsGooglesPlatformKeepsIt()
    {
        LogReader log = LogReader.FromNow();
        AdMobNetwork network = Network(new AdMobSettings());
        _java.Answer = new AdMobAnswer("", "", CanRequestAds: false, PrivacyOptions: false, Consent: 0);
        await network.Start(Setup(forChildren: true), new Moves(), _stopping.Token);
        Assert.Equal($"start {AdMobIds.DemoAppId} True", _java.Calls[0]);
        Assert.False(network.CanRequestAds);

        _java.Answer = new AdMobAnswer("", "", CanRequestAds: true, PrivacyOptions: true, AdMobConsent.Obtained);
        Assert.Equal(AdConsent.Answered, await network.AskConsent(_stopping.Token));
        Assert.True(network.CanRequestAds);
        Assert.True(network.PrivacyOptionsNeeded);

        _java.Answer = new AdMobAnswer("", "", CanRequestAds: true, PrivacyOptions: false, AdMobConsent.NotRequired);
        Assert.Equal(AdConsent.NotNeeded, await network.AskConsent(_stopping.Token));
        Assert.False(network.PrivacyOptionsNeeded);

        _java.Answer = new AdMobAnswer("INTERNET_ERROR", "No connection.", CanRequestAds: false, PrivacyOptions: false, Consent: 0);
        Assert.Equal(AdConsent.NotAsked, await network.AskConsent(_stopping.Token));
        Assert.False(network.CanRequestAds);
        Assert.Contains(AdsLog.Said(log, LogSeverity.Warning), said => said.Contains("AdMob could not ask for the player's consent", StringComparison.Ordinal) && said.Contains("No connection.", StringComparison.Ordinal));

        _java.Answer = new AdMobAnswer("", "", CanRequestAds: false, PrivacyOptions: false, Consent: 2);
        Assert.Equal(AdConsent.NotAsked, await network.AskConsent(_stopping.Token));

        _java.Answer = new AdMobAnswer("", "", CanRequestAds: true, PrivacyOptions: false, AdMobConsent.Obtained);
        await network.ShowPrivacyOptions(_stopping.Token);
        Assert.Equal(["start", "consent", "consent", "consent", "consent", "privacy"], _java.Calls.Select(call => call.Split(' ')[0]));
        Assert.True(network.CanRequestAds);
    }

    /// <summary>
    /// What the package's Java tells the banner covers is the game's banner area, and the safe area grows by it; a
    /// banner at the top is asked for at the top; and hidden, AdMob takes it away.
    /// </summary>
    [Fact]
    public void TheBannerTellsTheGameWhatItCovers()
    {
        AdMobNetwork network = Network(new AdMobSettings());
        Ads ads = Started(network);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => _java.Calls.Contains($"banner {AdMobIds.DemoBanner} False"));

        var covered = new SafeArea(0f, 0f, 61f, 0f);
        network.Moved(covered);
        _engine.Until(() => ads.BannerArea == covered);
        Assert.Equal([covered], _host.Covers);

        _engine.Within(() => ads.HideBanner());
        Assert.Equal("hide", _java.Calls[^1]);
        Assert.Equal(SafeArea.None, ads.BannerArea);

        var top = new AdNetworkSlot(Banner, AdKind.Banner, BannerEdge.Top);
        _ = network.ShowBanner(top, _stopping.Token);
        Assert.Equal($"banner {AdMobIds.DemoBanner} True", _java.Calls[^1]);
    }

    /// <summary>
    /// Project Settings > Ads > AdMob starts as Test Ads with Google's demo app ID, which needs nothing more; an ID
    /// AdMob doesn't write so is refused, and so are Google's demo IDs once Test Ads is off.
    /// </summary>
    [Fact]
    public void TheSettingsRefuseDemoIdsOnceTestAdsIsOff()
    {
        using World world = World.Create();
        AdsSettings.Register(world);
        AdMobSettings.Register(world);
        Assert.Empty(Problems(world, null));

        Assert.Equal(
            [("AndroidAppId", "An app ID is ca-app-pub-, digits, a ~ and digits, such as ca-app-pub-1234567890123456~1234567890."),
             ("Slots/0/AndroidAdUnitId", "An ad unit ID is ca-app-pub-, digits, a / and digits, such as ca-app-pub-1234567890123456/1234567890.")],
            Problems(world, """{"AndroidAppId": "ca-app-pub-123/456", "Slots": [{"Slot": "Between", "AndroidAdUnitId": "ca-app-pub-123~456"}]}"""));

        Assert.Equal(
            [("AndroidAppId", "Google's demo app ID shows only test ads. Give the app ID AdMob made for the game, or turn Test Ads on."),
             ("Slots/0/AndroidAdUnitId", "Google's demo ad units show only test ads. Give the ad unit AdMob made for the slot, or turn Test Ads on.")],
            Problems(world, $$"""{"TestAds": false, "Slots": [{"Slot": "Between", "AndroidAdUnitId": "{{AdMobIds.DemoInterstitial}}"}]}"""));

        Assert.Empty(Problems(world, $$"""{"TestAds": false, "AndroidAppId": "{{OwnApp}}", "Slots": [{"Slot": "Between", "AndroidAdUnitId": "{{OwnBetween}}"}]}"""));
        Assert.Equal(
            [("AndroidAppId", $"AdMob gives each app an app ID, which a build for Android needs. Google's demo app ID, {AdMobIds.DemoAppId}, tries Test Ads.")],
            Problems(world, """{"AndroidAppId": ""}"""));
    }

    /// <summary>Project Settings > Ads > AdMob's problems with <paramref name="fields"/>, each by its member's path; the slots are Ads' own.</summary>
    private static List<(string Path, string Message)> Problems(World world, string? fields)
    {
        Assert.Empty(world.UseSettings("ads", """
            {"abyssSettings": 1, "fields": {"Slots": [{"Name": "Between", "Kind": "Interstitial"}]}}
            """));
        Assert.Empty(world.UseSettings("ads-admob", fields is null ? null : $$"""{"abyssSettings": 1, "fields": {{fields}}}"""));
        return [.. world.CheckSettings("ads-admob").Select(problem => (problem.Path, problem.Message))];
    }

    private static AdNetworkSetup Setup(bool forChildren = false) =>
        new([new AdNetworkSlot(Between, AdKind.Interstitial, BannerEdge.Bottom)], forChildren);

    private async Task<AdFailure?> LoadAnswered(AdMobNetwork network, AdNetworkSlot slot, string error, string message = "")
    {
        _java.Answer = new AdMobAnswer(error, message, CanRequestAds: true, PrivacyOptions: false, AdMobConsent.NotRequired);
        return await network.Load(slot, _stopping.Token);
    }

    private async Task<AdResult> ShowAnswered(AdMobNetwork network, AdNetworkSlot slot, AdMobShown shown)
    {
        _java.Shown = shown;
        return await network.Show(slot, _stopping.Token);
    }

    private AdMobNetwork Network(AdMobSettings settings) => new(_java, () => settings, runsHere: true);

    private Ads Started(AdMobSettings settings) => Started(Network(settings));

    /// <summary>Ads with a banner, an interstitial and a rewarded slot, started from <paramref name="network"/> on the engine thread.</summary>
    private Ads Started(AdMobNetwork network)
    {
        var settings = new AdsSettings
        {
            Slots =
            [
                new AdSlotDefinition { Name = "Banner", Kind = AdKind.Banner },
                new AdSlotDefinition { Name = "Between", Kind = AdKind.Interstitial },
                new AdSlotDefinition { Name = "ExtraLife", Kind = AdKind.Rewarded },
            ],
        };
        var ads = new Ads(settings, _host);
        _ = _engine.Within(() => ads.Start(network, _stopping.Token));
        _engine.Drain();
        return ads;
    }

    /// <summary>What the banner was told to cover, where a test starts the network itself.</summary>
    private sealed class Moves : IAdNetworkEvents
    {
        public List<SafeArea> Told { get; } = [];

        public void BannerMoved(SafeArea covered) => Told.Add(covered);
    }
}

/// <summary>The package's Java, as a test stands in for it: each call written down, and answered at once as set.</summary>
internal sealed class FakeAdMob : IAdMobJava
{
    private readonly List<string> _calls = [];

    /// <summary>What every call but Show answers.</summary>
    public AdMobAnswer Answer { get; set; } = new("", "", CanRequestAds: true, PrivacyOptions: false, AdMobConsent.NotRequired);

    /// <summary>What Show answers.</summary>
    public AdMobShown Shown { get; set; } = new("shown", "", "");

    /// <summary>The calls made, in order: <c>load Between False ca-app-pub-.../...</c>.</summary>
    public List<string> Calls
    {
        get
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }
    }

    public Task<AdMobAnswer> Start(string app, bool children) => Called($"start {app} {children}");

    public Task<AdMobAnswer> Consent() => Called("consent");

    public Task<AdMobAnswer> PrivacyOptions() => Called("privacy");

    public Task<AdMobAnswer> Load(string slot, bool rewarded, string unit) => Called($"load {slot} {rewarded} {unit}");

    public Task<AdMobShown> Show(string slot)
    {
        Write($"show {slot}");
        return Task.FromResult(Shown);
    }

    public Task<AdMobAnswer> ShowBanner(string unit, bool top) => Called($"banner {unit} {top}");

    public void HideBanner() => Write("hide");

    private Task<AdMobAnswer> Called(string call)
    {
        Write(call);
        return Task.FromResult(Answer);
    }

    private void Write(string call)
    {
        lock (_calls)
        {
            _calls.Add(call);
        }
    }
}
