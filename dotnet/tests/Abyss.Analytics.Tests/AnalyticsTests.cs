namespace Abyss.Analytics.Tests;

/// <summary>
/// What Analytics sends, and when: each event to every service that runs here, in its session; nothing
/// before the player's consent where the game waits for it, and nothing at all once they say no; a
/// session from the start to the end, or to a long time in the background; one the game left going
/// ended as it starts again; and in the editor, each event shown and sent nowhere.
/// </summary>
public sealed class AnalyticsTests
{
    private static readonly BossDefeated Wyrm = new("Wyrm", 74.5f, Flawless: false);

    private readonly Clock _clock = new();
    private readonly Kept _kept = new();
    private readonly List<string> _said = [];

    /// <summary>
    /// An event goes to each service that runs here, with its fields as it wrote them, in the session
    /// it was sent in, which the service was told of first; a service that doesn't run here is told nothing.
    /// </summary>
    [Fact]
    public void AnEventIsSentWithItsFieldsInItsSessionToEachServiceThatRunsHere()
    {
        var here = new FakeService("Here");
        var elsewhere = new FakeService("Elsewhere", runsHere: false);
        Analytics analytics = Make(waitForConsent: false, services: [here, elsewhere]);
        analytics.Start(inEditor: false);
        analytics.Send(Wyrm);

        Assert.Equal(["started 1", "boss_defeated in 1"], here.Told);
        Assert.Empty(elsewhere.Told);
        Assert.Equal(["Here"], analytics.Services);
        AnalyticsRecord sent = Assert.Single(here.Records);
        Assert.Equal(
            [new AnalyticsField("boss", "Wyrm"), new AnalyticsField("seconds", 74.5), new AnalyticsField("flawless", false)],
            sent.Fields);
        Assert.Equal(_clock.Now, sent.Sent);
        Assert.Equal(Wyrm, sent.Event);
        Assert.Contains(sent.Session.Player.ToString("D"), _kept.Text, StringComparison.Ordinal);
    }

    /// <summary>What the game sends before it has started is sent as it starts, in the first session.</summary>
    [Fact]
    public void WhatIsSentBeforeTheGameStartsIsSentAsItStarts()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: false, services: [service]);
        analytics.Send(Wyrm);
        Assert.Empty(service.Told);

        analytics.Start(inEditor: false);
        Assert.Equal(["started 1", "boss_defeated in 1"], service.Told);
    }

    /// <summary>
    /// Waiting for consent, nothing leaves until the player says yes: then the session is told, and
    /// what waited is sent in it as it was sent. Their yes is kept, so the next run sends at once.
    /// </summary>
    [Fact]
    public void WaitingForConsentNothingLeavesUntilThePlayerSaysYes()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: true, services: [service]);
        analytics.Start(inEditor: false);
        DateTimeOffset first = _clock.Now;
        analytics.Send(Wyrm);
        _clock.Pass(5);
        analytics.Send(Wyrm with { Boss = "Hydra" });
        Assert.Empty(service.Told);
        Assert.Equal(AnalyticsConsent.Unknown, analytics.Consent);

        analytics.Consent = AnalyticsConsent.Granted;
        Assert.Equal(["started 1", "boss_defeated in 1", "boss_defeated in 1"], service.Told);
        Assert.Equal([first, first.AddSeconds(5)], service.Records.Select(record => record.Sent));
        Assert.Equal("Hydra", service.Records[1].Fields[0].Value);

        var again = new FakeService();
        Analytics next = Make(waitForConsent: true, services: [again]);
        Assert.Equal(AnalyticsConsent.Granted, next.Consent);
        next.Start(inEditor: false);
        next.Send(Wyrm);
        Assert.Equal(["ended 1 after 5s", "started 2", "boss_defeated in 2"], again.Told);
    }

    /// <summary>
    /// The player's no drops what waited and has the services and the device forget them; nothing is
    /// sent after it; and a yes later is a new player, from their first session.
    /// </summary>
    [Fact]
    public void ANoForgetsThePlayerAndAYesLaterIsANewOne()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: true, services: [service]);
        analytics.Start(inEditor: false);
        analytics.Consent = AnalyticsConsent.Granted;
        analytics.Send(Wyrm);
        Guid before = service.Records[0].Session.Player;

        analytics.Consent = AnalyticsConsent.Denied;
        analytics.Send(Wyrm);
        Assert.Equal(["started 1", "boss_defeated in 1", "forget"], service.Told);
        Assert.Contains("\"denied\"", _kept.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(before.ToString("D"), _kept.Text, StringComparison.Ordinal);

        analytics.Consent = AnalyticsConsent.Granted;
        analytics.Send(Wyrm);
        Assert.Equal(["started 1", "boss_defeated in 1", "forget", "started 1", "boss_defeated in 1"], service.Told);
        Assert.NotEqual(before, service.Records[1].Session.Player);
    }

    /// <summary>A no said before the game starts is kept, and nothing is sent as it starts.</summary>
    [Fact]
    public void ANoSaidBeforeTheGameStartsSendsNothing()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: false, services: [service]);
        analytics.Send(Wyrm);
        analytics.Consent = AnalyticsConsent.Denied;
        analytics.Start(inEditor: false);
        analytics.Send(Wyrm);

        Assert.Empty(service.Told);
    }

    /// <summary>
    /// A short time in the background keeps the session, and is left out of its length; a long one
    /// ends it as it went, and coming back starts the next. Going, the services send what they keep.
    /// </summary>
    [Fact]
    public void AShortTimeInTheBackgroundKeepsTheSessionAndALongOneStartsAnother()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: false, services: [service]);
        DateTimeOffset start = _clock.Now;
        analytics.Start(inEditor: false);

        _clock.Pass(60);
        analytics.Background(true);
        _clock.Pass(10);
        analytics.Background(false);
        _clock.Pass(30);
        analytics.Background(true);
        _clock.Pass(Analytics.SessionGap.TotalSeconds);
        analytics.Background(false);
        analytics.Send(Wyrm);

        Assert.Equal(["started 1", "flush", "flush", "ended 1 after 90s", "started 2", "boss_defeated in 2"], service.Told);
        Assert.Equal(start.AddSeconds(100), service.Ends[0].Ended);
        Assert.Equal(start.AddSeconds(120), service.Records[0].Session.Started);
    }

    /// <summary>Stopping ends the session and has the services send what they keep; nothing is sent after.</summary>
    [Fact]
    public void StoppingEndsTheSessionAndSendsWhatIsKept()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: false, services: [service]);
        analytics.Start(inEditor: false);
        _clock.Pass(42);
        analytics.Stop();
        analytics.Send(Wyrm);
        analytics.Stop();

        Assert.Equal(["started 1", "ended 1 after 42s", "flush"], service.Told);
        Assert.DoesNotContain("\"open\"", _kept.Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A session the game left going, as a crash leaves it, is ended as the game starts again, as it was
    /// last seen playing: kept now and then while it plays, not each frame.
    /// </summary>
    [Fact]
    public void ASessionLeftGoingIsEndedAsTheGameStartsAgainAsItWasLastSeen()
    {
        DateTimeOffset start = _clock.Now;
        Analytics crashed = Make(waitForConsent: false, services: [new FakeService()]);
        crashed.Start(inEditor: false);
        _clock.Pass(Analytics.SeenEvery.TotalSeconds + 1);
        crashed.Tick();
        _clock.Pass(10);
        crashed.Tick();

        _clock.Pass(1000);
        var service = new FakeService();
        Make(waitForConsent: false, services: [service]).Start(inEditor: false);
        Assert.Equal(["ended 1 after 31s", "started 2"], service.Told);
        Assert.Equal(start.AddSeconds(31), service.Ends[0].Ended);
    }

    /// <summary>A session the system ended in the background is ended as it went there.</summary>
    [Fact]
    public void ASessionEndedInTheBackgroundIsEndedAsItWentThere()
    {
        Analytics stopped = Make(waitForConsent: false, services: [new FakeService()]);
        stopped.Start(inEditor: false);
        _clock.Pass(50);
        stopped.Background(true);

        _clock.Pass(3600);
        var service = new FakeService();
        Make(waitForConsent: false, services: [service]).Start(inEditor: false);
        Assert.Equal(["ended 1 after 50s", "started 2"], service.Told);
    }

    /// <summary>
    /// In the editor, each event is shown with its fields and what becomes of it, and sent nowhere;
    /// with Send in Editor, it is sent too.
    /// </summary>
    [Fact]
    public void InTheEditorEachEventIsShownAndSentNowhereUnlessSettingsSay()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: true, services: [service]);
        analytics.Start(inEditor: true);
        analytics.Send(Wyrm);
        analytics.Consent = AnalyticsConsent.Granted;
        analytics.Send(Wyrm);
        analytics.Consent = AnalyticsConsent.Denied;
        analytics.Send(Wyrm);

        Assert.Empty(service.Told);
        Assert.Equal(
            [
                "boss_defeated boss=\"Wyrm\" seconds=74.5 flawless=false (waiting for the player's consent)",
                "boss_defeated boss=\"Wyrm\" seconds=74.5 flawless=false",
                "boss_defeated boss=\"Wyrm\" seconds=74.5 flawless=false (not sent: the player said no)",
            ],
            _said);

        _kept.Text = null;
        var tried = new FakeService();
        Analytics sending = Make(waitForConsent: false, sendInEditor: true, services: [tried]);
        sending.Start(inEditor: true);
        sending.Send(Wyrm);
        Assert.Equal(["started 1", "boss_defeated in 1"], tried.Told);
    }

    /// <summary>A service that throws is said in the log and keeps no other from being told, nor the game from going on.</summary>
    [Fact]
    public void AServiceThatFailsKeepsNoOtherFromBeingTold()
    {
        var failing = new FakeService("Failing") { Throws = true };
        var working = new FakeService("Working");
        Analytics analytics = Make(waitForConsent: false, services: [failing, working]);
        analytics.Start(inEditor: false);
        analytics.Send(Wyrm);
        analytics.Background(true);
        analytics.Stop();

        Assert.Equal(["started 1", "boss_defeated in 1", "flush", "ended 1 after 0s", "flush"], working.Told);
    }

    /// <summary>So many events wait for the player's answer, and the oldest are let go of past them.</summary>
    [Fact]
    public void AtMostSoManyEventsWaitForThePlayersAnswer()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: true, services: [service]);
        analytics.Start(inEditor: false);
        DateTimeOffset start = _clock.Now;
        for (int sent = 0; sent < Analytics.MostHeld + 5; sent++)
        {
            analytics.Send(Wyrm);
            _clock.Pass(1);
        }

        analytics.Consent = AnalyticsConsent.Granted;
        Assert.Equal(Analytics.MostHeld, service.Records.Count);
        Assert.Equal(start.AddSeconds(5), service.Records[0].Sent);
    }

    /// <summary>A service is added before the game starts, and once by its name.</summary>
    [Fact]
    public void AServiceAddedLateOrTwiceIsRefused()
    {
        Analytics analytics = Make(waitForConsent: false, services: [new FakeService("One")]);
        Assert.Throws<InvalidOperationException>(() => analytics.AddService(new FakeService("One")));
        analytics.Start(inEditor: false);
        Assert.Throws<InvalidOperationException>(() => analytics.AddService(new FakeService("Two")));
    }

    /// <summary>Where the player's data can't be read or written, the answer and sessions are kept for this run, and events still go.</summary>
    [Fact]
    public void WhereThePlayersDataIsRefusedItIsKeptForThisRun()
    {
        _kept.Refuses = true;
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: true, services: [service]);
        analytics.Start(inEditor: false);
        analytics.Consent = AnalyticsConsent.Granted;
        analytics.Send(Wyrm);

        Assert.Equal(AnalyticsConsent.Granted, analytics.Consent);
        Assert.Equal(["started 1", "boss_defeated in 1"], service.Told);
    }

    /// <summary>A file that can't be read is as none: the player is asked again.</summary>
    [Fact]
    public void AFileThatCannotBeReadAsksThePlayerAgain()
    {
        _kept.Text = "{ not json";
        Analytics analytics = Make(waitForConsent: true, services: [new FakeService()]);
        Assert.Equal(AnalyticsConsent.Unknown, analytics.Consent);
    }

    /// <summary>The standard events are sent by the names the services know them by.</summary>
    [Fact]
    public void TheStandardEventsAreSentByTheirNames()
    {
        var service = new FakeService();
        Analytics analytics = Make(waitForConsent: false, services: [service]);
        analytics.Start(inEditor: false);
        analytics.Send(new LevelStarted("Caves 1"));
        analytics.Send(new LevelCompleted("Caves 1", Score: 300));
        analytics.Send(new LevelFailed("Caves 2"));
        analytics.Send(new CurrencyEarned("Gems", 100, "Purchase", "gems_100"));
        analytics.Send(new CurrencySpent("Gems", 50, "Weapons", "Sword"));
        analytics.Send(new Purchased("gems_100", "Gems", 0.99m, "USD"));

        Assert.Equal(
            ["level_started", "level_completed", "level_failed", "currency_earned", "currency_spent", "purchased"],
            service.Records.Select(record => record.Name));
        Assert.Equal([new AnalyticsField("level", "Caves 2")], service.Records[2].Fields);
        Assert.Equal(0.99, service.Records[5].Fields[2].Value);
    }

    private Analytics Make(bool waitForConsent, bool sendInEditor = false, params IAnalyticsService[] services)
    {
        var analytics = new Analytics(
            new AnalyticsSettings { WaitForConsent = waitForConsent, SendInEditor = sendInEditor },
            _kept.State(),
            () => _clock.Now,
            _said.Add);
        foreach (IAnalyticsService service in services)
        {
            analytics.AddService(service);
        }

        return analytics;
    }
}
