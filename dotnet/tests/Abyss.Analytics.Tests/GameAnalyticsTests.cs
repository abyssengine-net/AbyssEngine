using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Abyss.Analytics.GameAnalytics;
using Abyss.Core;

namespace Abyss.Analytics.Tests;

/// <summary>
/// GameAnalytics as a service, against a collector the test answers: GameAnalytics asked for its
/// clock first, each event sent as GameAnalytics' own kind with what every event says, signed as it
/// checks; what waits kept in the player's data and crossed off as soon as GameAnalytics takes it,
/// without a frame; failures sent again later, refusals dropped, and the player forgotten.
/// </summary>
public sealed class GameAnalyticsTests
{
    private const string GameKey = "0123456789abcdef0123456789abcdef";
    private const string SecretKey = "0123456789abcdef0123456789abcdef01234567";
    private static readonly GameAnalyticsKeys Keys = new() { Platform = GameAnalyticsPlatform.Windows, GameKey = GameKey, SecretKey = SecretKey };
    private static readonly GameAnalyticsDevice Device = GameAnalyticsDevice.Desktop(GameAnalyticsPlatform.Windows, new Version(10, 0, 19045, 0));
    private static readonly BossDefeated Wyrm = new("Wyrm", 74.5f, Flawless: false);

    private readonly Clock _clock = new();
    private readonly FakeCollector _collector = new();
    private readonly KeptFiles _files = new();
    private readonly AnalyticsSession _session;

    public GameAnalyticsTests()
    {
        _session = new AnalyticsSession(Guid.NewGuid(), 3, _clock.Now, Guid.NewGuid());
        _collector.ServerTime = _clock.Now.ToUnixTimeSeconds();
    }

    /// <summary>GameAnalytics' own example of a signed body, and RFC 4231's of HMAC-SHA256, the same by .NET's and by the package's own, which a browser uses.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARequestIsSignedAsGameAnalyticsChecksIt(bool managed)
    {
        Assert.Equal("slnR8CKJtKtFDaESSrqnqQeUvp5FaVV7d5XHxt50N5A=", GameAnalyticsSigning.Sign("{\"test\": \"test\"}"u8, "16813a12f718bc5c620f56944e1abc3ea13ccbac", managed));
    }

    /// <summary>RFC 4231's examples of HMAC-SHA256, a key longer than a block among them, and .NET's own over every length a block's edges fall at.</summary>
    [Fact]
    public void ThePackagesHmacIsRfc4231s()
    {
        Assert.Equal("b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7", Convert.ToHexStringLower(GameAnalyticsSigning.Hmac(Enumerable.Repeat((byte)0x0b, 20).ToArray(), "Hi There"u8)));
        Assert.Equal("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843", Convert.ToHexStringLower(GameAnalyticsSigning.Hmac("Jefe"u8, "what do ya want for nothing?"u8)));
        Assert.Equal("60e431591ee0b67f0d8a26aacbf5b77f8e0bc6213728c5140546040f0ee37f54", Convert.ToHexStringLower(GameAnalyticsSigning.Hmac(Enumerable.Repeat((byte)0xaa, 131).ToArray(), "Test Using Larger Than Block-Size Key - Hash Key First"u8)));

        var random = new Random(7);
        for (int length = 0; length <= 200; length++)
        {
            byte[] key = new byte[length % 90];
            byte[] message = new byte[length];
            random.NextBytes(key);
            random.NextBytes(message);
            Assert.Equal(HMACSHA256.HashData(key, message), GameAnalyticsSigning.Hmac(key, message));
        }
    }

    /// <summary>
    /// GameAnalytics is asked for its clock first, and each event's time is moved to it; the session's
    /// start is sent as its <c>user</c> event with what every event says, each request signed with the
    /// secret key, and the file of what waits is gone once it is taken.
    /// </summary>
    [Fact]
    public async Task ASessionsStartIsSentAfterGameAnalyticsIsAskedForItsClock()
    {
        _collector.ServerTime = _clock.Now.ToUnixTimeSeconds() + 100;
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Step();
        await Settle(service);

        List<CollectorRequest> requests = _collector.Requests;
        Assert.Equal([$"/v2/{GameKey}/init", $"/v2/{GameKey}/events"], requests.Select(request => request.Path));
        foreach (CollectorRequest request in requests)
        {
            Assert.Equal(Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(SecretKey), Encoding.UTF8.GetBytes(request.Body))), request.Authorization);
        }

        using (JsonDocument init = JsonDocument.Parse(requests[0].Body))
        {
            Assert.Equal("windows", init.RootElement.GetProperty("platform").GetString());
            Assert.Equal("windows 10.0.19045", init.RootElement.GetProperty("os_version").GetString());
            Assert.Equal("rest api v2", init.RootElement.GetProperty("sdk_version").GetString());
        }

        JsonElement user = Assert.Single(Assert.Single(_collector.Batches));
        Assert.Equal("user", user.GetProperty("category").GetString());
        Assert.Equal(_clock.Now.ToUnixTimeSeconds() + 100, user.GetProperty("client_ts").GetInt64());
        Assert.Equal(2, user.GetProperty("v").GetInt32());
        Assert.Equal(_session.Player.ToString("D"), user.GetProperty("user_id").GetString());
        Assert.Equal(_session.Id.ToString("D"), user.GetProperty("session_id").GetString());
        Assert.Equal(3, user.GetProperty("session_num").GetInt32());
        Assert.Equal("windows", user.GetProperty("platform").GetString());
        Assert.Equal("windows 10.0.19045", user.GetProperty("os_version").GetString());
        Assert.Equal("unknown", user.GetProperty("manufacturer").GetString());
        Assert.Equal("unknown", user.GetProperty("device").GetString());
        Assert.Equal("rest api v2", user.GetProperty("sdk_version").GetString());
        Assert.Equal("1.2.3", user.GetProperty("build").GetString());
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>
    /// The standard events are GameAnalytics' own kinds: levels its progression, with how many times a
    /// level was tried as it ended; currencies its resources, spent as less; a purchase its business,
    /// in cents and numbered; and any other a design event, its fields its custom fields. The counts
    /// are kept for the next time the game runs.
    /// </summary>
    [Fact]
    public async Task TheStandardEventsAreGameAnalyticsOwnKinds()
    {
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Record(Recorded(new LevelStarted("World 1:Level 3")));
        service.Record(Recorded(new LevelFailed("World 1:Level 3", Score: 10)));
        service.Record(Recorded(new LevelFailed("World 1:Level 3")));
        service.Record(Recorded(new LevelCompleted("World 1:Level 3", Score: 50)));
        service.Record(Recorded(new CurrencyEarned("Gold coins", 25, "Quest", "Dragon")));
        service.Record(Recorded(new CurrencySpent("Gold", 10, "Shop", "Sword")));
        service.Record(Recorded(new Purchased("Gem pack", "Gems", 4.99m, "usd")));
        service.Record(Recorded(Wyrm));
        service.Record(Recorded(new Scored("Arcade", 1200)));
        service.Record(Recorded(new LevelFailed("Boss")));
        service.Flush();
        await Settle(service);

        JsonElement[] sent = Assert.Single(_collector.Batches);
        Assert.Equal(
            ["user", "progression", "progression", "progression", "progression", "resource", "resource", "business", "design", "design", "progression"],
            sent.Select(each => each.GetProperty("category").GetString()));

        Assert.Equal("Start:World 1:Level 3", sent[1].GetProperty("event_id").GetString());
        Assert.False(sent[1].TryGetProperty("attempt_num", out _));
        Assert.Equal(("Fail:World 1:Level 3", 1, 10), (sent[2].GetProperty("event_id").GetString(), sent[2].GetProperty("attempt_num").GetInt32(), sent[2].GetProperty("score").GetInt32()));
        Assert.Equal(2, sent[3].GetProperty("attempt_num").GetInt32());
        Assert.False(sent[3].TryGetProperty("score", out _));
        Assert.Equal(("Complete:World 1:Level 3", 3, 50), (sent[4].GetProperty("event_id").GetString(), sent[4].GetProperty("attempt_num").GetInt32(), sent[4].GetProperty("score").GetInt32()));

        Assert.Equal(("Source:Goldcoins:Quest:Dragon", 25.0), (sent[5].GetProperty("event_id").GetString(), sent[5].GetProperty("amount").GetDouble()));
        Assert.Equal(("Sink:Gold:Shop:Sword", -10.0), (sent[6].GetProperty("event_id").GetString(), sent[6].GetProperty("amount").GetDouble()));

        Assert.Equal("Gems:Gem pack", sent[7].GetProperty("event_id").GetString());
        Assert.Equal(499, sent[7].GetProperty("amount").GetInt64());
        Assert.Equal("USD", sent[7].GetProperty("currency").GetString());
        Assert.Equal(1, sent[7].GetProperty("transaction_num").GetInt64());

        Assert.Equal("boss_defeated", sent[8].GetProperty("event_id").GetString());
        Assert.False(sent[8].TryGetProperty("value", out _));
        JsonElement custom = sent[8].GetProperty("custom_fields");
        Assert.Equal("Wyrm", custom.GetProperty("boss").GetString());
        Assert.Equal(74.5, custom.GetProperty("seconds").GetDouble());
        Assert.Equal("false", custom.GetProperty("flawless").GetString());

        Assert.Equal("scored", sent[9].GetProperty("event_id").GetString());
        Assert.Equal(1200, sent[9].GetProperty("value").GetDouble());
        Assert.Equal("Arcade", sent[9].GetProperty("custom_fields").GetProperty("mode").GetString());
        Assert.False(sent[9].GetProperty("custom_fields").TryGetProperty("value", out _));

        // The game runs again: a completed level's tries start over, one failed goes on, and purchases are numbered on.
        GameAnalyticsService next = Make();
        next.SessionStarted(_session);
        next.Record(Recorded(new LevelFailed("World 1:Level 3")));
        next.Record(Recorded(new LevelFailed("Boss")));
        next.Record(Recorded(new Purchased("Gem pack", "Gems", 4.99m, "USD")));
        next.Flush();
        await Settle(next);

        JsonElement[] after = _collector.Batches[^1];
        Assert.Equal(1, after[1].GetProperty("attempt_num").GetInt32());
        Assert.Equal(2, after[2].GetProperty("attempt_num").GetInt32());
        Assert.Equal(2, after[3].GetProperty("transaction_num").GetInt64());
    }

    /// <summary>A name GameAnalytics would refuse is sent with its other characters written <c>_</c>, cut at 64, and <c>unknown</c> for none; a currency is its letters.</summary>
    [Fact]
    public void NamesAreSentAsGameAnalyticsTakesThem()
    {
        Assert.Equal("_______ 1!", GameAnalyticsEvents.Part("Уровень 1!"));
        Assert.Equal("a-b_c.(d)?", GameAnalyticsEvents.Part(" a-b_c.(d)? "));
        Assert.Equal(new string('x', 64), GameAnalyticsEvents.Part(new string('x', 70)));
        Assert.Equal("unknown", GameAnalyticsEvents.Part("   "));
        Assert.Equal("Goldcoins", GameAnalyticsEvents.Currency("Gold coins 2"));
        Assert.Equal("unknown", GameAnalyticsEvents.Currency("42"));
        Assert.Equal("a:b:c_d", GameAnalyticsEvents.Level("a:b:c:d"));
        Assert.Equal("unknown", GameAnalyticsEvents.Level(null));
        Assert.Equal("1.2.3", GameAnalyticsEvents.Build(" 1.2.3 "));
        Assert.Equal(32, GameAnalyticsEvents.Build(new string('9', 40)).Length);
    }

    /// <summary>What a platform says of the device is sent as GameAnalytics takes it: three numbers of a version, a browser's system checked, and <c>unknown</c> for nothing.</summary>
    [Fact]
    public void TheDeviceIsSentAsGameAnalyticsTakesIt()
    {
        Assert.Equal(new GameAnalyticsDevice("android", "android 14", "Google", "Pixel 8"), GameAnalyticsDevice.Android("14", "Google", "Pixel 8"));
        Assert.Equal(new GameAnalyticsDevice("android", "android 0", "unknown", "unknown"), GameAnalyticsDevice.Android("Baklava", null, " "));
        Assert.Equal(new GameAnalyticsDevice("ios", "ios 17.5.1", "apple", "iPhone15,2"), GameAnalyticsDevice.Ios("17.5.1", "iPhone15,2"));
        Assert.Equal("windows 10.0", GameAnalyticsDevice.Browser("windows 10.0").OsVersion);
        Assert.Equal("webgl 0", GameAnalyticsDevice.Browser("plan9 4").OsVersion);
        Assert.Equal("webgl 0", GameAnalyticsDevice.Browser(null).OsVersion);
        Assert.Equal("mac_osx 14.5.0", GameAnalyticsDevice.Desktop(GameAnalyticsPlatform.MacOS, new Version(14, 5, 0)).OsVersion);
        Assert.Equal("linux 6.5", GameAnalyticsDevice.Desktop(GameAnalyticsPlatform.Linux, new Version(6, 5)).OsVersion);
        Assert.Equal("1.2.3", GameAnalyticsDevice.Version("1.2.3.4"));
        Assert.Equal(64, GameAnalyticsDevice.Name(new string('m', 80)).Length);
    }

    /// <summary>The keys of the platform the game runs on are its; none, or ones GameAnalytics would not take, send nothing, and say why.</summary>
    [Fact]
    public void ThePlatformsKeysAreTheOnesSentWith()
    {
        var settings = new GameAnalyticsSettings
        {
            Keys =
            [
                Keys,
                new GameAnalyticsKeys { Platform = GameAnalyticsPlatform.Android, GameKey = "short", SecretKey = SecretKey },
            ],
        };

        Assert.Same(Keys, GameAnalyticsRules.KeysFor(settings, GameAnalyticsPlatform.Windows, out string? none));
        Assert.Null(none);
        Assert.Null(GameAnalyticsRules.KeysFor(settings, GameAnalyticsPlatform.Android, out string? wrong));
        Assert.Equal("the keys of Android in Project Settings > Analytics > GameAnalytics are not GameAnalytics' keys", wrong);
        Assert.Null(GameAnalyticsRules.KeysFor(settings, GameAnalyticsPlatform.IOS, out string? missing));
        Assert.Equal("Project Settings > Analytics > GameAnalytics has no keys for IOS", missing);
        Assert.False(Make(null).RunsHere);
        Assert.True(Make().RunsHere);
    }

    /// <summary>
    /// A batch GameAnalytics took is crossed off the player's data as soon as it answers, on the
    /// service's own thread, with no frame: as on a phone gone to the background, which runs none.
    /// </summary>
    [Fact]
    public async Task ABatchTakenIsCrossedOffWithoutAFrame()
    {
        GameAnalyticsService service = Make();
        _collector.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.SessionStarted(_session);
        service.Record(Recorded(Wyrm));
        service.Flush();
        await _collector.BatchCame.Task;

        // In flight, it is kept: a game stopped now sends it again.
        Assert.Equal(2, Lines().Length);

        _collector.Hold.SetResult();
        await Settle(service);
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>
    /// What the game could not send as it last ran is sent first as it runs again, once Analytics tells
    /// it something: never before, as from the editor where the game sends nowhere.
    /// </summary>
    [Fact]
    public async Task WhatWasLeftIsSentFirstOnceTheServiceIsTold()
    {
        _collector.Offline = true;
        GameAnalyticsService first = Make();
        first.SessionStarted(_session);
        first.Record(Recorded(Wyrm));
        first.Stop(TimeSpan.FromSeconds(10));
        await Settle(first);
        Assert.Equal(2, Lines().Length);

        _collector.Offline = false;
        GameAnalyticsService next = Make();
        next.Step();
        await Settle(next);
        Assert.Empty(_collector.Batches);

        var later = _session with { Id = Guid.NewGuid(), Number = 4 };
        next.SessionStarted(later);
        next.Step();
        await Settle(next);
        JsonElement[] sent = Assert.Single(_collector.Batches);
        Assert.Equal(
            [_session.Id.ToString("D"), _session.Id.ToString("D"), later.Id.ToString("D")],
            sent.Select(each => each.GetProperty("session_id").GetString()));
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>With no network, what waits is kept and sent again later, waiting twice as long after each failure, and not before.</summary>
    [Fact]
    public async Task WithNoNetworkWhatWaitsIsSentAgainLater()
    {
        _collector.Offline = true;
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        await Step(service);
        Assert.Single(_collector.Requests);

        await Pass(service, 19);
        Assert.Single(_collector.Requests);
        await Pass(service, 2);
        Assert.Equal(2, _collector.Requests.Count);

        _collector.Offline = false;
        await Pass(service, 39);
        Assert.Equal(2, _collector.Requests.Count);
        await Pass(service, 2);
        Assert.Single(_collector.Batches);
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>
    /// A batch the collector failed is kept and sent again; one it took is crossed off, and the events
    /// it lists as refused, as GameAnalytics answers a batch some of whose events it could not take,
    /// are said once, with why.
    /// </summary>
    [Fact]
    public async Task AFailedBatchIsSentAgainAndRefusedEventsAreSaid()
    {
        _collector.Answer = _ => (HttpStatusCode.ServiceUnavailable, string.Empty);
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        await Step(service);
        Assert.Single(_collector.Batches);
        Assert.Single(Lines());

        LogReader log = LogReader.FromNow();
        _collector.Answer = _ => (HttpStatusCode.OK, """[{"event":{"category":"business","event_id":"Gems:Bad","currency":"DOLLARS"},"errors":[{"error_type":"no_match","path":"/currency"}]}]""");
        await Pass(service, 21);
        Assert.Equal(2, _collector.Batches.Count);
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);

        service.Record(Recorded(Wyrm));
        service.Flush();
        await Settle(service);
        Assert.Single(Said(log), entry => entry.Severity == LogSeverity.Warning && entry.Message == "GameAnalytics refused some of the game's events: business Gems:Bad (no_match at /currency)");
    }

    /// <summary>A batch refused whole, as GameAnalytics answers one none of whose events it takes, is dropped, which is said.</summary>
    [Fact]
    public async Task ABatchRefusedWholeIsDroppedAndSaid()
    {
        LogReader log = LogReader.FromNow();
        _collector.Answer = _ => (HttpStatusCode.BadRequest, "[]");
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Record(Recorded(Wyrm));
        await Step(service);

        Assert.Single(_collector.Batches);
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
        Assert.Single(Said(log), entry => entry.Message == "GameAnalytics refused a batch of 2 of the game's events, saying nothing of why.");
    }

    /// <summary>Keys GameAnalytics refuses send nothing more as the game runs, which is said once; and neither does a game it turned off.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RefusedKeysOrAGameTurnedOffSendNothingMore(bool refused)
    {
        if (refused)
        {
            _collector.InitStatus = HttpStatusCode.Unauthorized;
        }
        else
        {
            _collector.Enabled = false;
        }

        LogReader log = LogReader.FromNow();
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        await Step(service);
        await Pass(service, 600);
        service.Record(Recorded(Wyrm));
        service.Flush();
        await Settle(service);

        Assert.Single(_collector.Requests);
        Assert.Empty(_collector.Batches);
        Assert.Single(Said(log), entry => entry.Source == "gameanalytics" && entry.Message.Contains(refused ? "refused the game key" : "turned off", StringComparison.Ordinal));
    }

    /// <summary>A batch too large for the collector is sent again in halves, and an event too large alone is let go of.</summary>
    [Fact]
    public async Task ABatchTooLargeIsSentAgainInHalves()
    {
        _collector.Answer = count => (count > 1 ? HttpStatusCode.RequestEntityTooLarge : HttpStatusCode.OK, string.Empty);
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Record(Recorded(Wyrm));
        service.Record(Recorded(Wyrm));
        service.Flush();
        await Settle(service);

        Assert.Equal([3, 1, 1, 1], _collector.Batches.Select(batch => batch.Length));
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>A batch holds at most 500 events: more are sent batch after batch.</summary>
    [Fact]
    public async Task ABatchHoldsAtMost500Events()
    {
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        for (int i = 0; i < 1199; i++)
        {
            service.Record(Recorded(Wyrm));
        }

        service.Flush();
        await Settle(service);
        Assert.Equal([500, 500, 200], _collector.Batches.Select(batch => batch.Length));
    }

    /// <summary>At most 2000 events wait, the oldest let go of past it, which is said once.</summary>
    [Fact]
    public async Task AtMost2000EventsWait()
    {
        _collector.Offline = true;
        LogReader log = LogReader.FromNow();
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        for (int i = 0; i < GameAnalyticsService.MostKept + 4; i++)
        {
            service.Record(Recorded(new Scored("Arcade", i)));
        }

        service.Flush();
        await Settle(service);
        string[] lines = Lines();
        Assert.Equal(GameAnalyticsService.MostKept, lines.Length);
        Assert.Contains("\"value\":4,", lines[0], StringComparison.Ordinal);
        Assert.Single(Said(log), entry => entry.Source == "gameanalytics" && entry.Message.Contains("oldest are let go of", StringComparison.Ordinal));
    }

    /// <summary>
    /// Forgotten, the player's events and counts are gone from memory and their data, and a batch in
    /// flight as they were is neither kept nor sent again, whatever GameAnalytics answers.
    /// </summary>
    [Fact]
    public async Task ForgottenNothingOfThePlayerIsKept()
    {
        _collector.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _collector.Answer = _ => (HttpStatusCode.ServiceUnavailable, string.Empty);
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Record(Recorded(new Purchased("Gem pack", "Gems", 4.99m, "USD")));
        service.Flush();
        await _collector.BatchCame.Task;
        Assert.NotNull(_files[GameAnalyticsFiles.StateName]);

        service.Forget();
        _collector.Hold.SetResult();
        await Settle(service);
        await Pass(service, 600);

        Assert.Single(_collector.Batches);
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
        Assert.Null(_files[GameAnalyticsFiles.StateName]);
    }

    /// <summary>Stopping, the game waits for what waits to be sent, so a batch GameAnalytics took is crossed off before it ends.</summary>
    [Fact]
    public void StoppingTheGameWaitsForWhatWaitsToBeSent()
    {
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.SessionEnded(_session, TimeSpan.FromSeconds(42.7), _clock.Now.AddSeconds(42.7));
        service.Stop(TimeSpan.FromSeconds(10));

        JsonElement end = Assert.Single(_collector.Batches)[1];
        Assert.Equal("session_end", end.GetProperty("category").GetString());
        Assert.Equal(42, end.GetProperty("length").GetInt64());
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>
    /// Stopping while a batch is still in flight, the session's end is kept in the player's data at
    /// once, so a game whose process ends as it stops sends it as it next runs.
    /// </summary>
    [Fact]
    public async Task StoppingWithABatchInFlightKeepsTheSessionsEndAtOnce()
    {
        _collector.Hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Flush();
        await _collector.BatchCame.Task;

        service.SessionEnded(_session, TimeSpan.FromSeconds(5), _clock.Now.AddSeconds(5));
        service.Stop(TimeSpan.Zero);
        Assert.Equal(2, Lines().Length);
        Assert.Contains("\"category\":\"session_end\"", Lines()[1], StringComparison.Ordinal);

        _collector.Hold.SetResult();
        await Settle(service);
        Assert.Equal([1, 1], _collector.Batches.Select(batch => batch.Length));
        Assert.Null(_files[GameAnalyticsFiles.QueueName]);
    }

    /// <summary>A line of the file that is no event is skipped; the rest are sent.</summary>
    [Fact]
    public async Task ALineOfTheFileThatIsNoEventIsSkipped()
    {
        _collector.Offline = true;
        GameAnalyticsService first = Make();
        first.SessionStarted(_session);
        first.Flush();
        await Settle(first);
        _files[GameAnalyticsFiles.QueueName] = "{\"client_ts\":12,\"half\n" + _files[GameAnalyticsFiles.QueueName] + "not an event\n";

        _collector.Offline = false;
        GameAnalyticsService next = Make();
        next.SessionStarted(_session);
        next.Flush();
        await Settle(next);
        Assert.Equal(2, Assert.Single(_collector.Batches).Length);
    }

    /// <summary>Where the player's data refuses its files, what waits is kept for this run, said once, and still sent.</summary>
    [Fact]
    public async Task WhereThePlayersDataRefusesWhatWaitsIsKeptForThisRun()
    {
        _files.Refuses = true;
        LogReader log = LogReader.FromNow();
        GameAnalyticsService service = Make();
        service.SessionStarted(_session);
        service.Record(Recorded(Wyrm));
        service.Flush();
        await Settle(service);

        Assert.Equal(2, Assert.Single(_collector.Batches).Length);
        Assert.Single(Said(log), entry => entry.Source == "gameanalytics" && entry.Message.Contains("kept for this run only", StringComparison.Ordinal));
    }

    private GameAnalyticsService Make() => Make(Keys);

    private GameAnalyticsService Make(GameAnalyticsKeys? keys) => new(
        keys,
        GameAnalyticsPlatform.Windows,
        () => Device,
        "1.2.3",
        _files.Files(),
        _collector,
        () => _clock.Now,
        managedSigning: false,
        collector: new Uri("https://collector.test/"));

    private AnalyticsRecord Recorded<T>(T sent)
        where T : IAnalyticsEvent
    {
        var fields = new AnalyticsFields();
        sent.WriteFields(fields);
        return new AnalyticsRecord(sent.EventName, fields, _clock.Now, _session, sent);
    }

    private string[] Lines() => (_files[GameAnalyticsFiles.QueueName] ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A frame: the service stepped, and what it started done.</summary>
    private static async Task Step(GameAnalyticsService service)
    {
        service.Step();
        await Settle(service);
    }

    /// <summary><paramref name="seconds"/> pass, then a frame.</summary>
    private async Task Pass(GameAnalyticsService service, double seconds)
    {
        _clock.Pass(seconds);
        await Step(service);
    }

    /// <summary>Waits for the service's work, until none goes on.</summary>
    private static async Task Settle(GameAnalyticsService service)
    {
        while (service.Running is { } work)
        {
            await work;
        }
    }

    private static List<LogEntry> Said(LogReader log)
    {
        List<LogEntry> said = [];
        log.Read(said);
        return said;
    }
}
