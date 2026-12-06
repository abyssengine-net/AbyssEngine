using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The numbers builds for the stores are made with, asked of the website: with the account signed in, for the game's
/// online project; in a cloud build, with the build's own token where its machine says; by nobody where neither is.
/// </summary>
public sealed class StoreNumbersTests
{
    private readonly StoreNumbersWebsite _website = new();

    private readonly Dictionary<string, string> _environment = [];

    /// <summary>Signed in, a build asks for the online project's app with the account, and is given the number past the last.</summary>
    [Fact]
    public async Task TheAccountAsksForTheOnlineProjectsApp()
    {
        AccountViewModel account = _website.SignedIn();
        var numbers = new StoreNumbers(() => account, () => StoreNumbersWebsite.Rocket, name => _environment.GetValueOrDefault(name));

        Assert.Equal(new StoreNumber(12, "abyss.test"), await numbers.AskAsync(BuildStore.GooglePlay, "net.acme.rocket", 12, Ct));
        Assert.Equal(new StoreNumber(13, "abyss.test"), await numbers.AskAsync(BuildStore.GooglePlay, "net.acme.rocket", 5, Ct));
        Assert.Equal(new StoreNumber(1, "abyss.test"), await numbers.AskAsync(BuildStore.AppStore, "net.acme.rocket", 1, Ct));
        string reserve = $"/api/v1/projects/{StoreNumbersWebsite.Rocket:D}/store-numbers/reserve";
        Assert.Equal(
            [
                ("POST", reserve, "Bearer abyss_pat_ada", """{"store":"GooglePlay","appId":"net.acme.rocket","desired":12}"""),
                ("POST", reserve, "Bearer abyss_pat_ada", """{"store":"GooglePlay","appId":"net.acme.rocket","desired":5}"""),
                ("POST", reserve, "Bearer abyss_pat_ada", """{"store":"AppStore","appId":"net.acme.rocket","desired":1}"""),
            ],
            _website.Asked.Where(asked => asked.Path.Contains("store-number", StringComparison.Ordinal)));
    }

    /// <summary>
    /// In a cloud build, the machine's address and the build's token are asked with, whoever is signed in or not; an
    /// address that is no website's is refused.
    /// </summary>
    [Fact]
    public async Task ACloudBuildAsksWithItsOwnToken()
    {
        _environment[StoreNumbers.UrlVariable] = "https://abyss.test/api/v1/cloud-builds/7e57/store-number";
        _environment[StoreNumbers.TokenVariable] = "the-builds-token";
        AccountViewModel account = _website.SignedOut();
        var numbers = new StoreNumbers(() => account, () => null, name => _environment.GetValueOrDefault(name));

        Assert.Equal(new StoreNumber(40, "abyss.test"), await numbers.AskAsync(BuildStore.AppStore, "net.acme.rocket", 40, Ct));
        Assert.Equal(
            ("POST", "/api/v1/cloud-builds/7e57/store-number", (string?)null, """{"token":"the-builds-token","store":"AppStore","appId":"net.acme.rocket","desired":40}"""),
            Assert.Single(_website.Asked));

        _environment[StoreNumbers.UrlVariable] = "file:///etc/passwd";
        SiteException refused = await Assert.ThrowsAsync<SiteException>(() => numbers.AskAsync(BuildStore.AppStore, "net.acme.rocket", 40, Ct));
        Assert.Contains(StoreNumbers.UrlVariable, refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// With no online project, or nobody signed in, nobody keeps a number and nothing is asked; nor for an account the
    /// website keeps none for, which it refuses as cloud builds are refused.
    /// </summary>
    [Fact]
    public async Task NobodyKeepsANumberWithNoOnlineProjectOrNobodySignedIn()
    {
        AccountViewModel signedIn = _website.SignedIn();
        AccountViewModel signedOut = _website.SignedOut();
        Assert.Null(await new StoreNumbers(() => signedIn, () => null, name => null).AskAsync(BuildStore.GooglePlay, "net.acme.rocket", 1, Ct));
        Assert.Null(await new StoreNumbers(() => signedOut, () => StoreNumbersWebsite.Rocket, name => null).AskAsync(BuildStore.GooglePlay, "net.acme.rocket", 1, Ct));
        Assert.DoesNotContain(_website.Asked, asked => asked.Path.Contains("store-number", StringComparison.Ordinal));

        _website.Refusal = "Cloud builds on abyssengine.net are open to its staff for now.";
        Assert.Null(await new StoreNumbers(() => signedIn, () => StoreNumbersWebsite.Rocket, name => null).AskAsync(BuildStore.GooglePlay, "net.acme.rocket", 1, Ct));
        Assert.Single(_website.Asked, asked => asked.Path.Contains("store-number", StringComparison.Ordinal));
    }

    /// <summary>The project's numbers are listed and set as the website keeps them, and what it refuses is said.</summary>
    [Fact]
    public async Task TheNumbersAreListedAndSet()
    {
        AccountViewModel account = _website.SignedIn();
        AbyssSite site = account.Site;
        string token = account.Token!;
        Guid rocket = StoreNumbersWebsite.Rocket;

        await site.SetStoreNumberAsync(rocket, BuildStore.GooglePlay, "net.acme.rocket", 1207, token, Ct);
        Assert.Equal(1208, await site.ReserveStoreNumberAsync(rocket, BuildStore.GooglePlay, "net.acme.rocket", 3, token, Ct));
        Assert.Equal([new SiteStoreNumber(BuildStore.GooglePlay, "net.acme.rocket", 1208, "ada")], await site.StoreNumbersAsync(rocket, token, Ct));

        _website.Refusal = "Only the owners and admins of 'acme' number the builds of its projects.";
        SiteException refused = await Assert.ThrowsAsync<SiteException>(() => site.SetStoreNumberAsync(rocket, BuildStore.GooglePlay, "net.acme.rocket", 1, token, Ct));
        Assert.Equal(_website.Refusal, refused.Message);
    }

    /// <summary>
    /// A list asked for before a number was set and answered after, which says the number as it was, does not take the
    /// one set back.
    /// </summary>
    [Fact]
    public void AListAskedBeforeANumberWasSetDoesNotTakeItBack()
    {
        _website.Keep(BuildStore.GooglePlay, "net.acme.rocket", 100);
        AccountViewModel account = _website.SignedIn();
        var numbers = new StoreNumbersViewModel(() => account, () => StoreNumbersWebsite.Rocket) { AskEvery = TimeSpan.Zero };
        Until(() =>
        {
            numbers.Watch();
            numbers.Pump();
            return numbers.LastOf(BuildStore.GooglePlay, "net.acme.rocket") == 100;
        });

        using var held = new ManualResetEventSlim();
        _website.Lists = held;
        int answered = _website.ListsAnswered;
        Until(() =>
        {
            numbers.Watch();
            numbers.Pump();
            return _website.Asked.Count(asked => asked.Method == "GET" && asked.Path.EndsWith("/store-numbers", StringComparison.Ordinal)) > answered;
        });

        numbers.SetNext(BuildStore.GooglePlay, "net.acme.rocket", 500);
        Until(() => _website.LastOf(BuildStore.GooglePlay, "net.acme.rocket") == 499);
        held.Set();
        Until(() => _website.ListsAnswered > answered);
        DateTime settled = DateTime.UtcNow + TimeSpan.FromMilliseconds(200);
        while (DateTime.UtcNow < settled)
        {
            numbers.Pump();
            Thread.Sleep(5);
        }

        Assert.Equal(499, numbers.LastOf(BuildStore.GooglePlay, "net.acme.rocket"));
    }

    private static void Until(Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(5);
        }
    }

    private static CancellationToken Ct => CancellationToken.None;
}

/// <summary>The website's store numbers, as far as builds and Player ask them, answering as the real one does.</summary>
internal sealed class StoreNumbersWebsite : HttpMessageHandler
{
    /// <summary>The online project the numbers are of.</summary>
    public static readonly Guid Rocket = Guid.Parse("0193a3c4-0000-7000-8000-000000000001");

    private readonly ConcurrentDictionary<(string Store, string App), int> _last = new();

    /// <summary>What was asked: the method, the path, the Authorization header and the body.</summary>
    public ConcurrentQueue<(string Method, string Path, string? Authorization, string Body)> Asked { get; } = new();

    /// <summary>What the website refuses the next change with; null for nothing.</summary>
    public string? Refusal { get; set; }

    /// <summary>Where set, holds each list asked for, answered with what the website kept as it was asked, until set.</summary>
    public ManualResetEventSlim? Lists { get; set; }

    /// <summary>How many lists the website has answered.</summary>
    public int ListsAnswered => _listsAnswered;

    private int _listsAnswered;

    /// <summary>The number the website keeps as the latest build's of an app for a store; null for none.</summary>
    public int? LastOf(BuildStore store, string app) => _last.TryGetValue((store.ToString(), app), out int last) ? last : null;

    /// <summary>Keeps <paramref name="last"/> as the latest build's number, as a build elsewhere would have.</summary>
    public void Keep(BuildStore store, string app, int last) => _last[(store.ToString(), app)] = last;

    /// <summary>An account of this website signed in, its token taken.</summary>
    public AccountViewModel SignedIn()
    {
        var site = new AbyssSite(new Uri("https://abyss.test"), this);
        var kept = new Kept();
        kept.Write(site.CredentialName, "abyss_pat_ada");
        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.Begin();
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (account.Token is null)
        {
            account.Pump();
            Assert.True(DateTime.UtcNow < until, "the account did not sign in");
            Thread.Sleep(5);
        }

        return account;
    }

    /// <summary>An account of this website nobody signed in to.</summary>
    public AccountViewModel SignedOut() => new(new AbyssSite(new Uri("https://abyss.test"), this), new Kept(), "ADA-PC");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri!.AbsolutePath;
        string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        Asked.Enqueue((request.Method.Method, path, request.Headers.Authorization?.ToString(), body));
        if (path == "/api/v1/account/tokens/current")
        {
            return Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}""");
        }

        if (Refusal is { } refusal && request.Method != HttpMethod.Get)
        {
            return new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { title = "Forbidden", status = 403, detail = refusal }), Encoding.UTF8, "application/problem+json"),
            };
        }

        if (path.EndsWith("/store-numbers", StringComparison.Ordinal) && request.Method == HttpMethod.Get)
        {
            string listed = "[" + string.Join(",", _last.Select(each => $$"""{"store":"{{each.Key.Store}}","appId":"{{each.Key.App}}","last":{{each.Value}},"updatedAt":"2026-12-06T10:00:00Z","updatedBy":"ada"}""")) + "]";
            Lists?.Wait(cancellationToken);
            Interlocked.Increment(ref _listsAnswered);
            return Json(listed);
        }

        using JsonDocument asked = JsonDocument.Parse(body);
        (string, string) key = (asked.RootElement.GetProperty("store").GetString()!, asked.RootElement.GetProperty("appId").GetString()!);
        if (request.Method == HttpMethod.Put)
        {
            _last[key] = asked.RootElement.GetProperty("last").GetInt32();
            return Json("{}");
        }

        int desired = asked.RootElement.GetProperty("desired").GetInt32();
        int number = _last.AddOrUpdate(key, desired, (_, last) => Math.Max(desired, last + 1));
        return Json($$"""{"number":{{number}}}""");
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }
}
