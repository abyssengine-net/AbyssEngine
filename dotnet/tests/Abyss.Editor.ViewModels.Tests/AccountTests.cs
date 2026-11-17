using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// The editor signed in to the website: the browser sent to its page and back to a port on the computer, the code
/// exchanged for the computer's token, kept in the secret store the Hub and every editor share, and signed out.
/// </summary>
/// <remarks>
/// Against a website that is a stand-in answering as the real one does, a store in memory, and a browser that is
/// this test following the page's address back to the editor, as the real one does once the user says yes.
/// </remarks>
public sealed class AccountTests
{
    private static readonly Uri Address = new("https://abyss.test");

    [Fact]
    public void TheComputersNameIsWhatTheWebsiteTakes()
    {
        Assert.Equal("ADA-PC", AccountViewModel.DeviceName("ADA-PC"));
        Assert.Equal("Ada’s MacBook Pro", AccountViewModel.DeviceName("Ada’s MacBook Pro"));
        Assert.Equal("Компьютер-Ады", AccountViewModel.DeviceName("Компьютер/Ады"));
        Assert.Equal("ada.local", AccountViewModel.DeviceName("  -ada.local "));
        Assert.Equal(new string('a', 40), AccountViewModel.DeviceName(new string('a', 50)));
        Assert.Equal("Computer", AccountViewModel.DeviceName("..."));
        Assert.Equal("Computer", AccountViewModel.DeviceName(string.Empty));
    }

    [Fact]
    public void TheWebsitesPageIsAskedWithTheChallengeTheStateAndTheComputer()
    {
        var site = new AbyssSite(new Uri("https://abyss.test/some/page?x=1"));
        Assert.Equal(new Uri("https://abyss.test"), site.Address);
        Assert.Equal("AbyssEngine:https://abyss.test", site.CredentialName);
        Assert.Equal("AbyssEngine:http://localhost:5100", new AbyssSite(new Uri("http://localhost:5100/")).CredentialName);

        Uri page = site.AuthorizeAddress(new Uri("http://127.0.0.1:51234/signed-in"), "the-challenge", "the state", "Ada’s Mac");
        Assert.Equal("/authorize-app", page.AbsolutePath);
        Dictionary<string, string> query = QueryOf(page);
        Assert.Equal("http://127.0.0.1:51234/signed-in", query["redirect_uri"]);
        Assert.Equal("the-challenge", query["code_challenge"]);
        Assert.Equal("S256", query["code_challenge_method"]);
        Assert.Equal("the state", query["state"]);
        Assert.Equal("Ada’s Mac", query["device"]);
        Assert.Equal("editor", query["app"]);
    }

    [Fact]
    public void TheChallengeIsTheSecretsSha256InBase64Url()
    {
        // RFC 7636, appendix B.
        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", LoopbackSignIn.ChallengeOf("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"));
        using var signIn = LoopbackSignIn.Start();
        Assert.Matches("^[A-Za-z0-9_-]{43}$", signIn.Verifier);
        Assert.Equal(LoopbackSignIn.ChallengeOf(signIn.Verifier), signIn.Challenge);
        Assert.Equal("127.0.0.1", signIn.RedirectUri.Host);
        Assert.Equal("/signed-in", signIn.RedirectUri.AbsolutePath);
    }

    [Fact]
    public async Task TheBrowserBringsTheCodeBack_WithTheState_AndAnythingElseIsWaitedPast()
    {
        using var signIn = LoopbackSignIn.Start();
        using var browser = new HttpClient();
        Task<string> code = signIn.CodeAsync(CancellationToken.None);

        HttpResponseMessage icon = await browser.GetAsync(new Uri(signIn.RedirectUri, "/favicon.ico"));
        Assert.Equal(HttpStatusCode.NotFound, icon.StatusCode);
        HttpResponseMessage another = await browser.GetAsync($"{signIn.RedirectUri}?code=theirs&state=not-this-one");
        Assert.Equal(HttpStatusCode.BadRequest, another.StatusCode);
        HttpResponseMessage near = await browser.GetAsync($"{signIn.RedirectUri}-not?code=theirs&state={signIn.State}");
        Assert.Equal(HttpStatusCode.NotFound, near.StatusCode);
        Assert.False(code.IsCompleted);

        // As a browser writes a form's query: a space a plus, and a plus %2B.
        HttpResponseMessage back = await browser.GetAsync($"{signIn.RedirectUri}?code=the%2Bcode+too&state={Uri.EscapeDataString(signIn.State)}");
        Assert.Equal(HttpStatusCode.OK, back.StatusCode);
        Assert.Contains("signed in on this computer", await back.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("no-store", back.Headers.CacheControl?.ToString());
        Assert.Equal("the+code too", await code.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task AUserWhoSaysNoOnTheWebsite_EndsTheSignIn()
    {
        using var signIn = LoopbackSignIn.Start();
        using var browser = new HttpClient();
        Task<string> code = signIn.CodeAsync(CancellationToken.None);

        HttpResponseMessage back = await browser.GetAsync($"{signIn.RedirectUri}?error=access_denied&state={Uri.EscapeDataString(signIn.State)}");
        Assert.Contains("cancelled", await back.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        SignInRefusedException refused = await Assert.ThrowsAsync<SignInRefusedException>(() => code.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("access_denied", refused.Error);
    }

    [Fact]
    public async Task ASignInGivenUp_StopsWaiting()
    {
        using var signIn = LoopbackSignIn.Start();
        using var giveUp = new CancellationTokenSource();
        Task<string> code = signIn.CodeAsync(giveUp.Token);
        await giveUp.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => code.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void SigningIn_KeepsTheComputersToken_AndSaysWhom()
    {
        var website = new Website();
        var store = new MemoryStore();
        AccountViewModel account = Account(website, store);
        var said = new List<string>();
        account.Said += said.Add;
        Uri? opened = null;
        account.BrowserRequested += page =>
        {
            opened = page;
            Follow(page, "the-code");
        };

        account.Begin();
        Assert.Equal(AccountState.SignedOut, account.State);
        Assert.True(account.SignIn.CanExecute(null));

        account.SignIn.Execute(null);
        Assert.Equal(AccountState.SigningIn, account.State);
        Assert.True(account.CancelSignIn.CanExecute(null));
        Until(account, () => account.State is AccountState.SignedIn);

        Assert.Equal("ada", account.UserName);
        Assert.False(account.Unverified);
        Assert.Equal("abyss_pat_ada", account.Token);
        Assert.Equal("abyss_pat_ada", store.Read("AbyssEngine:https://abyss.test"));
        Assert.Contains("Signed in as ada.", said);
        Assert.Equal("ADA-PC", QueryOf(opened!)["device"]);

        // The code was given with the secret behind the page's challenge, and the address the browser came back to.
        using JsonDocument exchanged = JsonDocument.Parse(website.Body("POST /api/v1/auth/app-token"));
        Assert.Equal("the-code", exchanged.RootElement.GetProperty("code").GetString());
        Assert.Equal(QueryOf(opened!)["code_challenge"], LoopbackSignIn.ChallengeOf(exchanged.RootElement.GetProperty("verifier").GetString()!));
        Assert.Equal(QueryOf(opened!)["redirect_uri"], exchanged.RootElement.GetProperty("redirectUri").GetString());
    }

    [Fact]
    public void SigningOut_ForgetsTheToken_AndRevokesIt()
    {
        var website = new Website();
        var store = new MemoryStore();
        store.Write("AbyssEngine:https://abyss.test", "abyss_pat_ada");
        AccountViewModel account = Account(website, store);
        account.Begin();
        Until(account, () => account.UserName is not null);

        account.SignOut.Execute(null);
        Assert.Equal(AccountState.SignedOut, account.State);
        Assert.Null(account.Token);
        Assert.Null(store.Read("AbyssEngine:https://abyss.test"));
        Until(account, () => website.Asked("DELETE /api/v1/account/tokens/current"));
        Assert.Equal("Bearer abyss_pat_ada", website.Authorization("DELETE /api/v1/account/tokens/current"));
    }

    [Fact]
    public void AKeptSignIn_IsCheckedWithTheWebsite_AndOneItNoLongerTakesIsForgotten()
    {
        var website = new Website();
        var store = new MemoryStore();
        store.Write("AbyssEngine:https://abyss.test", "abyss_pat_ada");
        AccountViewModel account = Account(website, store);

        account.Begin();
        Assert.Equal(AccountState.SignedIn, account.State);
        Assert.True(account.Unverified);
        Until(account, () => !account.Unverified);
        Assert.Equal("ada", account.UserName);
        Assert.Equal("Bearer abyss_pat_ada", website.Authorization("GET /api/v1/account/tokens/current"));

        // Revoked on the website's Access tokens page since.
        website.Revoked = true;
        var later = Account(website, store);
        var said = new List<string>();
        later.Said += said.Add;
        later.Begin();
        Until(later, () => later.State is AccountState.SignedOut);
        Assert.Null(store.Read("AbyssEngine:https://abyss.test"));
        Assert.Contains("The sign-in on this computer has ended: sign in again.", said);
    }

    [Fact]
    public void AComputerThatCannotReachTheWebsite_StaysSignedIn_Unverified()
    {
        var website = new Website { Offline = true };
        var store = new MemoryStore();
        store.Write("AbyssEngine:https://abyss.test", "abyss_pat_ada");
        AccountViewModel account = Account(website, store);

        account.Begin();
        Until(account, () => website.Asked("GET /api/v1/account/tokens/current"));
        Thread.Sleep(100);
        account.Pump();
        Assert.Equal((AccountState.SignedIn, true, (string?)null), (account.State, account.Unverified, account.UserName));
        Assert.Equal("abyss_pat_ada", account.Token);
    }

    [Fact]
    public void AnotherEditorsSignIn_IsFoundAsTheMenuOpens_AndBeforeSigningIn()
    {
        var website = new Website();
        var store = new MemoryStore();
        AccountViewModel account = Account(website, store);
        account.BrowserRequested += _ => Assert.Fail("No page is opened: the computer is signed in already.");
        account.Begin();
        Assert.Equal(AccountState.SignedOut, account.State);

        // The Hub signs the computer in.
        store.Write("AbyssEngine:https://abyss.test", "abyss_pat_ada");
        account.SignIn.Execute(null);
        Until(account, () => account.UserName == "ada");

        // And out.
        store.Delete("AbyssEngine:https://abyss.test");
        account.Recheck();
        Assert.Equal(AccountState.SignedOut, account.State);
    }

    [Fact]
    public void ASignInCancelledOrRefused_LeavesTheComputerSignedOut()
    {
        var website = new Website();
        var store = new MemoryStore();
        AccountViewModel account = Account(website, store);
        var said = new List<string>();
        account.Said += said.Add;
        account.Begin();

        account.SignIn.Execute(null);
        account.CancelSignIn.Execute(null);
        Until(account, () => account.State is AccountState.SignedOut);
        Assert.Contains("Signing in was cancelled.", said);

        account.BrowserRequested += page => Follow(page, code: null);
        account.SignIn.Execute(null);
        Until(account, () => said.Count == 2);
        Assert.Equal(AccountState.SignedOut, account.State);
        Assert.Equal("Signing in was cancelled on the website.", said[1]);
        Assert.Null(store.Read("AbyssEngine:https://abyss.test"));
    }

    [Fact]
    public void ACodeTheWebsiteRefuses_SaysWhy()
    {
        var website = new Website { RefuseCode = true };
        var store = new MemoryStore();
        AccountViewModel account = Account(website, store);
        var said = new List<string>();
        account.Said += said.Add;
        account.BrowserRequested += page => Follow(page, "late");
        account.Begin();

        account.SignIn.Execute(null);
        Until(account, () => account.Problem is not null);
        Assert.Equal(AccountState.SignedOut, account.State);
        Assert.Equal("Signing in did not work: This sign-in expired, was finished already, or is another's: sign in again.", account.Problem);
        Assert.Equal([account.Problem!], said);
        Assert.Null(store.Read("AbyssEngine:https://abyss.test"));
    }

    [Fact]
    public void AStoreThatCannotBeRead_LeavesTheComputerSignedOut_SayingWhy()
    {
        AccountViewModel account = Account(new Website(), new BrokenStore());
        account.Begin();
        Assert.Equal((AccountState.SignedOut, "The keychain is locked."), (account.State, account.Problem));
    }

    [Fact]
    public void WindowsCredentialManager_KeepsReplacesAndForgetsASecret()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // A name of the test's own, forgotten whatever happens: never the computer's real sign-in.
        string name = $"AbyssEngine-test:{Guid.NewGuid():N}";
        ISecretStore store = SecretStores.ForThisComputer();
        try
        {
            Assert.Null(store.Read(name));
            store.Write(name, "abyss_pat_first");
            Assert.Equal("abyss_pat_first", store.Read(name));
            store.Write(name, "abyss_pat_second’s");
            Assert.Equal("abyss_pat_second’s", store.Read(name));
            store.Delete(name);
            Assert.Null(store.Read(name));
            store.Delete(name);
        }
        finally
        {
            store.Delete(name);
        }
    }

    private static AccountViewModel Account(Website website, ISecretStore store) =>
        new(new AbyssSite(Address, website), store, "ADA-PC");

    /// <summary>The browser, once the user said yes (a code) or no (none): sent back to the editor with the page's state.</summary>
    private static void Follow(Uri page, string? code)
    {
        Dictionary<string, string> query = QueryOf(page);
        string answer = code is null ? "error=access_denied" : $"code={Uri.EscapeDataString(code)}";
        _ = Task.Run(async () =>
        {
            using var browser = new HttpClient();
            using HttpResponseMessage back = await browser.GetAsync($"{query["redirect_uri"]}?{answer}&state={Uri.EscapeDataString(query["state"])}");
        });
    }

    private static Dictionary<string, string> QueryOf(Uri page) =>
        page.Query.TrimStart('?').Split('&').Select(pair => pair.Split('=', 2)).ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));

    /// <summary>Pumps what landed until something holds, for ten seconds at most.</summary>
    private static void Until(AccountViewModel account, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            account.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(10);
        }
    }

    private sealed class MemoryStore : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    private sealed class BrokenStore : ISecretStore
    {
        public string? Read(string name) => throw new SecretStoreException("The keychain is locked.");

        public void Write(string name, string secret) => throw new SecretStoreException("The keychain is locked.");

        public void Delete(string name) => throw new SecretStoreException("The keychain is locked.");
    }

    /// <summary>The website, as far as signing in goes, answering as the real one does.</summary>
    private sealed class Website : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, (string? Authorization, string Body)> _asked = new();

        public bool Revoked { get; set; }

        public bool Offline { get; init; }

        public bool RefuseCode { get; init; }

        public bool Asked(string request) => _asked.ContainsKey(request);

        public string? Authorization(string request) => _asked[request].Authorization;

        public string Body(string request) => _asked[request].Body;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            _asked[key] = (request.Headers.Authorization?.ToString(), body);
            Assert.Equal(Address.Host, request.RequestUri.Host);
            if (Offline)
            {
                throw new HttpRequestException("No such host is known.");
            }

            return key switch
            {
                "POST /api/v1/auth/app-token" when RefuseCode => Problem(HttpStatusCode.UnprocessableEntity, "This sign-in expired, was finished already, or is another's: sign in again."),
                "POST /api/v1/auth/app-token" => Json("""{"token":"abyss_pat_ada","id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","expiresAt":"2027-10-24T00:00:00+00:00"}"""),
                "GET /api/v1/account/tokens/current" when Revoked => new HttpResponseMessage(HttpStatusCode.Unauthorized),
                "GET /api/v1/account/tokens/current" => Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire"],"expiresAt":"2027-10-24T00:00:00+00:00"}"""),
                "DELETE /api/v1/account/tokens/current" => new HttpResponseMessage(HttpStatusCode.NoContent),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
            new(status) { Content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, object> { ["status"] = (int)status, ["detail"] = detail }), Encoding.UTF8, "application/problem+json") };
    }
}
