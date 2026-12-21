using Abyss.Core;

namespace Abyss.Ads.Tests;

/// <summary>
/// The <see cref="Ads"/> service against a stand-in network: a full-screen ad loaded ahead for each slot and again once
/// shown or run out, a failed load tried again later and later, nothing loaded before consent, the game's sound muted
/// while an ad shows, the banner shown, switched and hidden, the network picked for where the game plays, and what
/// can't be shown answered at once.
/// </summary>
[Collection(AdsLog.Name)]
public sealed class AdsTests : IDisposable
{
    private static readonly AdSlotKey Banner = new("Banner");
    private static readonly AdSlotKey TopBanner = new("TopBanner");
    private static readonly AdSlotKey Between = new("Between");
    private static readonly AdSlotKey ExtraLife = new("ExtraLife");
    private static readonly AdSlotKey Missing = new("Missing");

    private static readonly AdFailure Unfilled = new(AdError.NoFill, "Nothing to give.");

    private readonly Pump _engine = new();
    private readonly FakeHost _host = new();
    private readonly CancellationTokenSource _stopping = new();

    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
    }

    /// <summary>
    /// Each full-screen slot has an ad loaded for it as the game starts, so it is ready before the game asks, and
    /// another once it was shown; a banner, a slot with no name and a second of the same name are not loaded.
    /// </summary>
    [Fact]
    public async Task EachFullScreenSlotIsLoadedAheadAndAgainOnceShown()
    {
        var network = new FakeNetwork();
        Ads ads = Started(network);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));

        Assert.Equal(["start", "consent"], network.Calls.Take(2));
        Assert.Equal(1, network.Count("load Between"));
        Assert.Equal(1, network.Count("load ExtraLife"));
        Assert.Equal(
            [
                new AdNetworkSlot(Banner, AdKind.Banner, BannerEdge.Bottom),
                new AdNetworkSlot(TopBanner, AdKind.Banner, BannerEdge.Top),
                new AdNetworkSlot(Between, AdKind.Interstitial, BannerEdge.Bottom),
                new AdNetworkSlot(ExtraLife, AdKind.Rewarded, BannerEdge.Bottom),
            ],
            network.Setup?.Slots);
        Assert.False(ads.IsReady(Banner));
        Assert.False(ads.IsReady(Missing));

        Assert.Equal(new AdResult(AdOutcome.Shown), await _engine.Until(_engine.Within(() => ads.Show(Between))));
        _engine.Until(() => network.Count("load Between") == 2 && ads.IsReady(Between));
        Assert.Equal(1, network.Count("load ExtraLife"));
    }

    /// <summary>
    /// While a full-screen ad shows, FullScreen is true, the game's sound is muted, and another can't be shown; once it
    /// closes the sound is put back as it was - still muted where the game had muted it - and a rewarded slot's ad
    /// that was watched is a reward.
    /// </summary>
    [Fact]
    public async Task AFullScreenAdMutesTheGameUntilItCloses()
    {
        var network = new FakeNetwork();
        var answer = new TaskCompletionSource<AdResult>();
        network.ShowAnswer = _ => answer.Task;
        Ads ads = Started(network);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));

        Task<AdResult> showing = _engine.Within(() => ads.Show(ExtraLife));
        Assert.True(ads.FullScreen);
        Assert.True(_host.Muted);
        Assert.False(ads.IsReady(ExtraLife));
        AdResult busy = await _engine.Until(_engine.Within(() => ads.Show(Between)));
        Assert.Equal(AdError.Busy, busy.Failure?.Error);

        answer.SetResult(new AdResult(AdOutcome.Rewarded));
        AdResult shown = await _engine.Until(showing);
        Assert.True(shown.Rewarded);
        Assert.False(ads.FullScreen);
        Assert.Equal([true, false], _host.Mutes);

        _host.Muted = true;
        _host.Mutes.Clear();
        network.ShowAnswer = _ => Task.FromResult(new AdResult(AdOutcome.Shown));
        Assert.Equal(AdOutcome.Shown, (await _engine.Until(_engine.Within(() => ads.Show(Between)))).Outcome);
        Assert.Equal([true, true], _host.Mutes);
        Assert.True(_host.Muted);
    }

    /// <summary>
    /// Only a rewarded slot's ad has a reward to give, whatever the network said; a network that throws as it shows
    /// is a failure, and the sound is put back all the same.
    /// </summary>
    [Fact]
    public async Task OnlyARewardedSlotRewardsAndAThrownShowFails()
    {
        var network = new FakeNetwork { ShowAnswer = _ => Task.FromResult(new AdResult(AdOutcome.Rewarded)) };
        Ads ads = Started(network);
        _engine.Until(() => ads.IsReady(Between));

        Assert.Equal(new AdResult(AdOutcome.Shown), await _engine.Until(_engine.Within(() => ads.Show(Between))));

        network.ShowAnswer = _ => throw new InvalidOperationException("The phone said no.");
        _engine.Until(() => ads.IsReady(Between));
        AdResult thrown = await _engine.Until(_engine.Within(() => ads.Show(Between)));
        Assert.Equal(new AdFailure(AdError.Other, "Fake failed: The phone said no."), thrown.Failure);
        Assert.False(ads.FullScreen);
        Assert.False(_host.Muted);
    }

    /// <summary>A slot whose ad hasn't loaded is answered NotReady at once, never a wait in front of the player.</summary>
    [Fact]
    public async Task ASlotWithNoneLoadedIsNotReadyAtOnce()
    {
        var network = new FakeNetwork { LoadAnswer = _ => new TaskCompletionSource<AdFailure?>().Task };
        Ads ads = Started(network);
        _engine.Until(() => network.Count("load Between") == 1);

        Task<AdResult> shown = _engine.Within(() => ads.Show(Between));
        Assert.True(shown.IsCompletedSuccessfully);
        Assert.Equal(new AdResult(AdOutcome.NotReady), await shown);
        Assert.False(ads.IsReady(Between));
        Assert.Equal(0, network.Count("show Between"));
    }

    /// <summary>
    /// A load that failed is tried again after 2 seconds, then twice as long each time up to 64, and said in the log
    /// once; one that loads starts the waits over, and the next failure is said again.
    /// </summary>
    [Fact]
    public async Task AFailedLoadIsTriedAgainEachTimeTwiceAsLate()
    {
        LogReader log = LogReader.FromNow();
        bool failing = true;
        var network = new FakeNetwork { LoadAnswer = slot => Task.FromResult(slot.Key == Between && failing ? Unfilled : null) };
        Ads ads = Started(network);
        _engine.Until(() => _host.Waited.Count == 1 && ads.IsReady(ExtraLife));
        for (int waits = 2; waits <= 7; waits++)
        {
            _host.Pass(_host.Waited[^1]);
            _engine.Until(() => _host.Waited.Count == waits);
        }

        Assert.Equal([2d, 4d, 8d, 16d, 32d, 64d, 64d], _host.Waited.Select(wait => wait.TotalSeconds));
        Assert.Equal(7, network.Count("load Between"));
        Assert.False(ads.IsReady(Between));
        string said = "No ad could be loaded for Between from Fake, so it isn't ready, and is tried again: NoFill: Nothing to give.";
        Assert.Equal([said], AdsLog.Said(log, LogSeverity.Warning));

        failing = false;
        _host.Pass(TimeSpan.FromSeconds(64));
        _engine.Until(() => ads.IsReady(Between));
        failing = true;
        Assert.Equal(AdOutcome.Shown, (await _engine.Until(_engine.Within(() => ads.Show(Between)))).Outcome);
        _engine.Until(() => _host.Waited.Count == 8);
        Assert.Equal(TimeSpan.FromSeconds(2), _host.Waited[^1]);
        Assert.Equal([said], AdsLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// An ad held past the network's lifetime for it is no longer ready, and another is loaded; one that runs out while
    /// it shows is loaded again only once it closed.
    /// </summary>
    [Fact]
    public async Task AnAdThatRunsOutIsLoadedAgain()
    {
        var network = new FakeNetwork { LoadedAdLifetime = TimeSpan.FromHours(1) };
        Ads ads = Started(network);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife) && _host.Waiting == 2);

        _host.Pass(TimeSpan.FromMinutes(59));
        Assert.True(ads.IsReady(Between));
        _host.Pass(TimeSpan.FromMinutes(1));
        Assert.False(ads.IsReady(Between));
        _engine.Until(() => network.Count("load Between") == 2 && network.Count("load ExtraLife") == 2);
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife) && _host.Waiting == 2);

        var answer = new TaskCompletionSource<AdResult>();
        network.ShowAnswer = _ => answer.Task;
        Task<AdResult> showing = _engine.Within(() => ads.Show(ExtraLife));
        _host.Pass(TimeSpan.FromHours(1));
        _engine.Until(() => network.Count("load Between") == 3);
        _engine.Settle();
        Assert.Equal(2, network.Count("load ExtraLife"));

        answer.SetResult(new AdResult(AdOutcome.Shown));
        await _engine.Until(showing);
        _engine.Until(() => network.Count("load ExtraLife") == 3 && ads.IsReady(ExtraLife));
    }

    /// <summary>
    /// Nothing is loaded before the player answered consent, asked as the game starts; the game asking it meanwhile
    /// waits for the same form, not a second.
    /// </summary>
    [Fact]
    public async Task NothingIsLoadedBeforeConsent()
    {
        var consent = new TaskCompletionSource<AdConsent>();
        var network = new FakeNetwork { CanRequestAds = false, ConsentAnswer = () => consent.Task };
        Ads ads = Started(network);
        Task<AdConsent> asked = Task.Run(() => ads.AskConsent());
        _engine.Settle();

        Assert.Equal(["start", "consent"], network.Calls);
        Assert.Equal(AdOutcome.NotReady, (await _engine.Until(_engine.Within(() => ads.Show(ExtraLife)))).Outcome);
        Assert.False(asked.IsCompleted);

        network.CanRequestAds = true;
        consent.SetResult(AdConsent.Answered);
        Assert.Equal(AdConsent.Answered, await _engine.Until(asked));
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));
        Assert.Equal(1, network.Count("consent"));
    }

    /// <summary>
    /// With Ask Consent At Start off, the game asks it when it chooses, and nothing loads before where it is needed; a
    /// player who answered before, as the network says, has ads loaded at once without being asked.
    /// </summary>
    [Fact]
    public async Task WithAskingAtStartOffTheGameAsksIt()
    {
        var network = new FakeNetwork { CanRequestAds = false };
        Ads ads = Started(network, askAtStart: false);
        _engine.Settle();
        Assert.Equal(["start"], network.Calls);

        network.ConsentAnswer = () =>
        {
            network.CanRequestAds = true;
            return Task.FromResult(AdConsent.Answered);
        };
        Assert.Equal(AdConsent.Answered, await _engine.Until(_engine.Within(() => ads.AskConsent())));
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));

        var answeredBefore = new FakeNetwork();
        Ads again = Started(answeredBefore, askAtStart: false);
        _engine.Until(() => again.IsReady(Between) && again.IsReady(ExtraLife));
        Assert.Equal(0, answeredBefore.Count("consent"));
    }

    /// <summary>
    /// The game offers privacy options where the network says the law asks it, once it started; they open the
    /// network's form, and loading starts where the answer now allows it.
    /// </summary>
    [Fact]
    public async Task PrivacyOptionsOpenTheNetworksFormAgain()
    {
        var network = new FakeNetwork { CanRequestAds = false, PrivacyOptionsNeeded = true };
        Ads ads = Made();
        Assert.False(ads.PrivacyOptionsNeeded);
        Start(ads, network);
        Assert.True(ads.PrivacyOptionsNeeded);
        _engine.Settle();
        Assert.False(ads.IsReady(Between));

        network.CanRequestAds = true;
        await _engine.Until(_engine.Within(() => ads.ShowPrivacyOptions()));
        Assert.Equal(1, network.Count("privacy"));
        _engine.Until(() => ads.IsReady(Between) && ads.IsReady(ExtraLife));
    }

    /// <summary>
    /// A banner asked for before the game started shows once ads may be asked for; asked again it is no change; what
    /// it covers is told, from any thread, and the display told it where it changed, for the safe area to keep clear
    /// of; another shown takes its place; hidden, it covers nothing, whatever the network tells late; and the game
    /// stopping lets go of what it covered.
    /// </summary>
    [Fact]
    public async Task ABannerShowsSwitchesAndHides()
    {
        var network = new FakeNetwork();
        Ads ads = Made();
        ads.ShowBanner(Banner);
        Assert.Equal(SafeArea.None, ads.BannerArea);
        Start(ads, network);
        _engine.Until(() => network.Count("banner Banner") == 1);
        CancellationToken first = network.BannerWanted;

        _engine.Within(() => ads.ShowBanner(Banner));
        var covered = new SafeArea(0f, 0f, 84f, 0f);
        await Task.Run(() => network.Events!.BannerMoved(covered));
        await Task.Run(() => network.Events!.BannerMoved(covered));
        _engine.Until(() => ads.BannerArea == covered);
        _engine.Settle();
        Assert.Equal([covered], _host.Covers);

        _engine.Within(() => ads.ShowBanner(TopBanner));
        Assert.Equal(SafeArea.None, ads.BannerArea);
        Assert.True(first.IsCancellationRequested);
        _engine.Until(() => network.Count("banner TopBanner") == 1);

        _engine.Within(ads.HideBanner);
        _engine.Within(ads.HideBanner);
        await Task.Run(() => network.Events!.BannerMoved(new SafeArea(90f, 0f, 0f, 0f)));
        _engine.Settle();
        Assert.Equal(SafeArea.None, ads.BannerArea);
        Assert.Equal(
            ["start", "consent", "banner Banner", "hide", "banner TopBanner", "hide"],
            network.Calls.Where(call => !call.StartsWith("load ", StringComparison.Ordinal)));
        Assert.Equal([covered, SafeArea.None], _host.Covers);

        _engine.Within(() => ads.ShowBanner(Banner));
        await Task.Run(() => network.Events!.BannerMoved(covered));
        _engine.Until(() => ads.BannerArea == covered);
        await _stopping.CancelAsync();
        Assert.Equal([covered, SafeArea.None, covered, SafeArea.None], _host.Covers);
    }

    /// <summary>A banner asked of a full-screen slot, or of none, is said in the log once each, and the banner shown stays.</summary>
    [Fact]
    public void ABannerOfAWrongSlotIsSaidOnce()
    {
        LogReader log = LogReader.FromNow();
        var network = new FakeNetwork();
        Ads ads = Started(network);
        _engine.Within(() =>
        {
            ads.ShowBanner(Banner);
            for (int frame = 0; frame < 3; frame++)
            {
                ads.ShowBanner(Between);
                ads.ShowBanner(Missing);
            }
        });
        _engine.Settle();

        Assert.Equal(
            [
                "Between isn't a banner, so ShowBanner shows nothing for it: Show shows it.",
                "No slot in Project Settings > Ads is called Missing, so no banner is shown.",
            ],
            AdsLog.Said(log, LogSeverity.Warning));
        Assert.Equal(1, network.Count("banner Banner"));
        Assert.Equal(0, network.Count("hide"));
    }

    /// <summary>A banner that couldn't be shown is tried again later and later, said once, until the game hides it.</summary>
    [Fact]
    public void ABannerThatFailedIsTriedAgainUntilHidden()
    {
        LogReader log = LogReader.FromNow();
        var network = new FakeNetwork { BannerAnswer = _ => Task.FromResult<AdFailure?>(Unfilled) };
        Ads ads = Started(network);
        _engine.Within(() => ads.ShowBanner(Banner));
        _engine.Until(() => _host.Waited.Count == 1);
        _host.Pass(TimeSpan.FromSeconds(2));
        _engine.Until(() => _host.Waited.Count == 2);

        Assert.Equal(2, network.Count("banner Banner"));
        Assert.Equal([2d, 4d], _host.Waited.Select(wait => wait.TotalSeconds));
        _engine.Within(ads.HideBanner);
        Assert.Equal(0, _host.Waiting);
        _host.Pass(TimeSpan.FromSeconds(4));
        _engine.Settle();
        Assert.Equal(2, network.Count("banner Banner"));
        Assert.Equal(
            ["No banner could be shown for Banner from Fake, and it is tried again: NoFill: Nothing to give."],
            AdsLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// Where no network runs nothing is shown, every call answers at once, and the log says why, once; a game with no
    /// slots isn't told.
    /// </summary>
    [Fact]
    public async Task WithNoNetworkNothingIsShown()
    {
        LogReader log = LogReader.FromNow();
        Ads ads = Started(null);

        Assert.Null(ads.Network);
        Assert.Equal(AdError.NoNetwork, (await _engine.Until(_engine.Within(() => ads.Show(Between)))).Failure?.Error);
        Assert.False(ads.IsReady(Between));
        Assert.Equal(AdConsent.NotNeeded, await _engine.Until(_engine.Within(() => ads.AskConsent())));
        await _engine.Until(_engine.Within(() => ads.ShowPrivacyOptions()));
        Assert.False(ads.PrivacyOptionsNeeded);
        _engine.Within(() => ads.ShowBanner(Banner));
        Assert.Equal(SafeArea.None, ads.BannerArea);
        Assert.Equal(
            ["No ad network runs where the game does: no network's package in the game is for this platform. No ad is shown."],
            AdsLog.Said(log, LogSeverity.Info));

        LogReader none = LogReader.FromNow();
        var slotless = new Ads(new AdsSettings(), _host);
        _ = _engine.Within(() => slotless.Start(null, _stopping.Token));
        Assert.Empty(AdsLog.Said(none, LogSeverity.Info));
    }

    /// <summary>A slot that isn't in Project Settings > Ads, or is a banner, fails Show as UnknownSlot, saying which.</summary>
    [Fact]
    public async Task ShowRefusesASlotItCannotShow()
    {
        Ads ads = Started(new FakeNetwork());

        Assert.Equal(
            new AdFailure(AdError.UnknownSlot, "No slot in Project Settings > Ads is called Missing."),
            (await _engine.Until(_engine.Within(() => ads.Show(Missing)))).Failure);
        Assert.Equal(
            new AdFailure(AdError.UnknownSlot, "Banner is a banner, which ShowBanner shows."),
            (await _engine.Until(_engine.Within(() => ads.Show(Banner)))).Failure);
    }

    /// <summary>
    /// A network that couldn't start is asked nothing more: the log says why, each show fails with it, consent isn't
    /// asked, and no privacy options are offered.
    /// </summary>
    [Fact]
    public async Task ANetworkThatCouldNotStartShowsNothing()
    {
        LogReader log = LogReader.FromNow();
        var failure = new AdFailure(AdError.NotConnected, "No connection.");
        var network = new FakeNetwork { StartFailure = failure, PrivacyOptionsNeeded = true };
        Ads ads = Started(network);
        _engine.Within(() => ads.ShowBanner(Banner));

        Assert.Equal(failure, (await _engine.Until(_engine.Within(() => ads.Show(Between)))).Failure);
        Assert.Equal(AdConsent.NotAsked, await _engine.Until(_engine.Within(() => ads.AskConsent())));
        Assert.False(ads.PrivacyOptionsNeeded);
        _engine.Settle();
        Assert.Equal(["start"], network.Calls);
        Assert.Equal(
            ["Fake could not be started, so no ad is shown as the game runs: NotConnected: No connection."],
            AdsLog.Said(log, LogSeverity.Warning));
    }

    /// <summary>
    /// In the editor the editor's network shows the ads, whatever else runs; a build the first given that runs where
    /// it does, and none where none runs. A network given once the game started is refused.
    /// </summary>
    [Fact]
    public void TheNetworkIsPickedForWhereTheGamePlays()
    {
        var away = new FakeNetwork("Away") { RunsHere = false };
        var first = new FakeNetwork("First");
        var test = new FakeNetwork("Test");
        Ads ads = Made();
        ads.AddNetwork(away);
        ads.AddNetwork(first);
        ads.AddNetwork(new FakeNetwork("Second"));

        Assert.Same(test, ads.Pick(inEditor: true, test));
        Assert.Same(first, ads.Pick(inEditor: false, test));
        Ads nowhere = Made();
        nowhere.AddNetwork(away);
        Assert.Null(nowhere.Pick(inEditor: false, null));

        Start(ads, first);
        Assert.Equal("First", ads.Network);
        Assert.Throws<InvalidOperationException>(() => ads.AddNetwork(new FakeNetwork("Late")));
    }

    /// <summary>
    /// Show, AskConsent and ShowPrivacyOptions called on another thread ask the network on the engine thread; one made
    /// before the game started waits for it.
    /// </summary>
    [Fact]
    public async Task CallsFromAnotherThreadRunOnTheEngineThread()
    {
        var network = new FakeNetwork { PrivacyOptionsNeeded = true };
        Ads ads = Made();
        Task<AdConsent> early = Task.Run(() => ads.AskConsent());
        Start(ads, network);
        Assert.Equal(AdConsent.NotNeeded, await _engine.Until(early));
        _engine.Until(() => ads.IsReady(Between));

        Assert.Equal(AdOutcome.Shown, (await _engine.Until(Task.Run(() => ads.Show(Between)))).Outcome);
        await _engine.Until(Task.Run(() => ads.ShowPrivacyOptions()));

        Assert.All(network.CalledOn, on => Assert.Same(_engine, on));
        Assert.Equal(1, network.Count("show Between"));
        Assert.Equal(1, network.Count("privacy"));
    }

    /// <summary>As the game stops, what waits to be tried again is let go of, and nothing more is loaded.</summary>
    [Fact]
    public void StoppingLetsGoOfWhatWaits()
    {
        var network = new FakeNetwork { LoadAnswer = _ => Task.FromResult<AdFailure?>(Unfilled) };
        Started(network);
        _engine.Until(() => _host.Waiting == 2);

        _stopping.Cancel();
        _engine.Settle();
        Assert.Equal(0, _host.Waiting);
        _host.Pass(TimeSpan.FromMinutes(1));
        _engine.Settle();
        Assert.Equal(1, network.Count("load Between"));
        Assert.Equal(1, network.Count("load ExtraLife"));
    }

    private static AdsSettings Settings(bool askAtStart) => new()
    {
        Slots =
        [
            new() { Name = "Banner", Kind = AdKind.Banner },
            new() { Name = "TopBanner", Kind = AdKind.Banner, Edge = BannerEdge.Top },
            new() { Name = "Between", Kind = AdKind.Interstitial },
            new() { Name = "ExtraLife", Kind = AdKind.Rewarded },
            new() { Name = string.Empty, Kind = AdKind.Rewarded },
            new() { Name = "Between", Kind = AdKind.Rewarded },
        ],
        AskConsentAtStart = askAtStart,
    };

    private Ads Made(bool askAtStart = true) => new(Settings(askAtStart), _host);

    private Ads Started(IAdNetwork? network, bool askAtStart = true)
    {
        Ads ads = Made(askAtStart);
        Start(ads, network);
        return ads;
    }

    /// <summary>Starts <paramref name="ads"/> as the game's start does, on the engine thread.</summary>
    private void Start(Ads ads, IAdNetwork? network)
    {
        _ = _engine.Within(() => ads.Start(network, _stopping.Token));
        _engine.Drain();
    }
}
