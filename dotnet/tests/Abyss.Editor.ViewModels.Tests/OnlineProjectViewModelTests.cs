using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Project Settings' Services: a game linked to an online project in <c>settings/project.json</c>, the project made
/// on the website or one of the account's linked, shown as the website tells of it, or said to be none of the
/// account's; and unlinked, the file keeping all else it says.
/// </summary>
public sealed class OnlineProjectViewModelTests : IDisposable
{
    private static readonly Guid Rocket = Guid.Parse("01a1ecfa-0000-7000-8000-000000000001");
    private static readonly Guid Theirs = Guid.Parse("01a1ecfa-0000-7000-8000-0000000000ff");

    private readonly string _game = Path.Combine(Directory.CreateTempSubdirectory("abyss-services-").FullName, "Space Race");
    private readonly Website _website = new();

    public OnlineProjectViewModelTests()
    {
        Directory.CreateDirectory(_game);
        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()), VersionControl = ProjectStamp.Git }).Write(_game);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(_game)!, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>
    /// Not linked, the page lists the account's projects and teams, and names a new one after the game's folder; made
    /// for a team, it is the game's, written in the file with what the file said before.
    /// </summary>
    [Fact]
    public void AProjectIsMadeForTheGameAndLinkedInItsFile()
    {
        OnlineProjectViewModel services = Services();
        Until(services, () => services.Teams.Count > 0);
        Assert.Null(services.Linked);
        Assert.Equal("Space Race", services.NewName);
        Assert.Equal([Rocket], services.Projects.Select(p => p.Id));
        Assert.Equal([new SiteTeam("acme", "Acme Games")], services.Teams);

        services.NewName = "  Space Race  ";
        services.NewTeam = "acme";
        services.Create();
        Until(services, () => services.Project is not null);

        Assert.Equal(("Space Race", "acme", true), (services.Project!.Name, services.Project.Owner, services.Project.Team));
        Assert.Equal(services.Project.Id, services.Linked);
        ProjectStamp stamp = ProjectStamp.Read(_game)!;
        Assert.Equal((services.Project.Id, ProjectStamp.Git), (stamp.OnlineProject, stamp.VersionControl));
        Assert.True(stamp.Game.Known);
        Assert.Equal("Bearer abyss_pat_ada", _website.Authorization("POST /api/v1/projects"));
    }

    /// <summary>
    /// Linked, the project is shown as the website tells of it; one the account has none of is said so, its projects
    /// listed to link another; and unlinked, the file names none, keeping all else it says.
    /// </summary>
    [Fact]
    public void ALinkedProjectIsShownOrSaidToBeNoneOfTheAccounts()
    {
        (ProjectStamp.Read(_game)! with { OnlineProject = Rocket }).Write(_game);
        OnlineProjectViewModel services = Services();
        Until(services, () => services.Project is not null);
        Assert.Equal(("Rocket", false), (services.Project!.Name, services.Missing));

        (ProjectStamp.Read(_game)! with { OnlineProject = Theirs }).Write(_game);
        services.Open(_game);
        services.Look();
        Until(services, () => services.Missing);
        Assert.Null(services.Project);
        Assert.Equal([Rocket], services.Projects.Select(p => p.Id));

        services.Link(services.Projects[0]);
        Assert.Equal(Rocket, ProjectStamp.Read(_game)!.OnlineProject);
        Assert.False(services.Missing);

        services.Unlink();
        ProjectStamp unlinked = ProjectStamp.Read(_game)!;
        Assert.Null(unlinked.OnlineProject);
        Assert.Equal(ProjectStamp.Git, unlinked.VersionControl);
        Assert.DoesNotContain("onlineProject", File.ReadAllText(ProjectStamp.FileIn(_game)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A computer signed in before its sign-in made projects is told to sign in again; and signed out, nothing is asked
    /// of the website.
    /// </summary>
    [Fact]
    public void AnOldSignInIsToldToSignInAgain_AndNoneAsksNothing()
    {
        _website.CreateRefused = true;
        OnlineProjectViewModel services = Services();
        Until(services, () => services.Teams.Count > 0);
        services.Create();
        Until(services, () => services.Problem is not null);
        Assert.Contains("sign out of the editor and in again", services.Problem, StringComparison.Ordinal);
        Assert.Null(ProjectStamp.Read(_game)!.OnlineProject);

        int asked = _website.Asked.Count;
        OnlineProjectViewModel signedOut = Services(signedIn: false);
        signedOut.Look();
        Assert.False(signedOut.SignedIn);
        Assert.False(signedOut.Busy);
        Assert.Equal(asked, _website.Asked.Count);
    }

    /// <summary>Teams the website will not tell of leave the account's projects listed and its own to be made, and nothing said.</summary>
    [Fact]
    public void TeamsNotToldLeaveTheAccountsOwnToBeMade()
    {
        _website.TeamsRefused = true;
        OnlineProjectViewModel services = Services();
        Until(services, () => services.Projects.Count > 0);
        Assert.Empty(services.Teams);
        Assert.Null(services.Problem);
        Assert.False(services.Busy);
    }

    private OnlineProjectViewModel Services(bool signedIn = true)
    {
        var kept = new Kept();
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.Begin();
        var services = new OnlineProjectViewModel(() => account);
        services.Open(_game);
        if (signedIn)
        {
            Until(services, () => account.Token is not null);
        }

        services.Look();
        return services;
    }

    private static void Until(OnlineProjectViewModel services, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (true)
        {
            services.Account.Pump();
            services.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, "what was waited for did not happen");
            Thread.Sleep(5);
        }
    }

    private sealed class Kept : ISecretStore
    {
        private readonly ConcurrentDictionary<string, string> _kept = new();

        public string? Read(string name) => _kept.GetValueOrDefault(name);

        public void Write(string name, string secret) => _kept[name] = secret;

        public void Delete(string name) => _kept.TryRemove(name, out _);
    }

    /// <summary>The website, as far as projects go, answering as the real one does.</summary>
    private sealed class Website : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, string?> _authorization = new();

        public bool CreateRefused { get; set; }

        public bool TeamsRefused { get; set; }

        public ConcurrentQueue<string> Asked { get; } = new();

        public string? Authorization(string request) => _authorization.GetValueOrDefault(request);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string key = $"{request.Method} {request.RequestUri!.AbsolutePath}";
            _authorization[key] = request.Headers.Authorization?.ToString();
            Asked.Enqueue(key);
            return key switch
            {
                "GET /api/v1/account/tokens/current" => Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}"""),
                "GET /api/v1/projects" => Json($"[{Project(Rocket, "Rocket", null)}]"),
                "GET /api/v1/projects/teams" when TeamsRefused => Problem(HttpStatusCode.Forbidden, "An access token cannot do this. Sign in as yourself."),
                "GET /api/v1/projects/teams" => Json("""[{"name":"acme","displayName":"Acme Games"}]"""),
                "GET /api/v1/account/publishers" => Problem(HttpStatusCode.Forbidden, "An access token cannot do this. Sign in as yourself."),
                "POST /api/v1/projects" when CreateRefused => Problem(HttpStatusCode.Forbidden, "The token may not do this."),
                "POST /api/v1/projects" => await MadeAsync(request, cancellationToken),
                _ when key == $"GET /api/v1/projects/{Rocket:D}" => Json(Project(Rocket, "Rocket", null)),
                _ => Problem(HttpStatusCode.NotFound, "You have no such project."),
            };
        }

        private static async Task<HttpResponseMessage> MadeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using JsonDocument asked = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            string name = asked.RootElement.GetProperty("name").GetString()!;
            string? team = asked.RootElement.TryGetProperty("team", out JsonElement named) ? named.GetString() : null;
            return Json(Project(Guid.CreateVersion7(), name, team), HttpStatusCode.Created);
        }

        private static string Project(Guid id, string name, string? team) =>
            team is null
                ? $$"""{"id":"{{id:D}}","name":"{{name}}","owner":{"kind":"User","name":"ada","displayName":"ada"},"role":"Owner","createdAt":"2026-11-18T00:00:00+00:00"}"""
                : $$"""{"id":"{{id:D}}","name":"{{name}}","owner":{"kind":"Team","name":"{{team}}","displayName":"Acme Games"},"role":"Admin","createdAt":"2026-11-18T00:00:00+00:00"}""";

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
            new(status) { Content = new StringContent($$"""{"status":{{(int)status}},"detail":"{{detail}}"}""", Encoding.UTF8, "application/problem+json") };
    }
}
