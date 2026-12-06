using System.Collections.Concurrent;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Build Settings' Cloud Build: the game's files packed as a clone has them, sent straight to storage and the build
/// queued for the online project the game is linked to; the project's builds listed; a built game downloaded and
/// unpacked into the game's <c>builds</c>.
/// </summary>
public sealed class CloudBuildViewModelTests : IDisposable
{
    private static readonly Guid Rocket = Guid.Parse("01a1ecfa-0000-7000-8000-000000000001");
    private static readonly Guid Made = Guid.Parse("01a1ecfa-0000-7000-8000-0000000000b1");

    private readonly string _game = Path.Combine(Directory.CreateTempSubdirectory("abyss-cloud-").FullName, "Space Race");
    private readonly Website _website = new();
    private readonly ConcurrentQueue<Uri> _browsed = new();

    public CloudBuildViewModelTests()
    {
        Directory.CreateDirectory(_game);
        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()), OnlineProject = Rocket }).Write(_game);
        foreach ((string file, string text) in new[]
        {
            ("scripts/Game.cs", "class Game { }"),
            ("assets/textures/ship.png", "png"),
            ("cache/manifest.json", "{}"),
            ("builds/win64/Space Race.exe", "exe"),
            ("bin/Debug/Space Race.dll", "dll"),
            ("scripts/obj/project.assets.json", "{}"),
            (".git/HEAD", "ref: refs/heads/main"),
            ("packages/.gitignore", "/*/*.csproj\n/abyss.physics2d/\n"),
            ("packages/abyss.physics2d/package.json", "{}"),
            ("packages/acme.tools/package.json", "{}"),
        })
        {
            string path = Path.Combine(_game, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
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

    /// <summary>What a clone has is sent: not the cache, the builds, Git's folder, C#'s bin and obj, or the engine's packages a build puts back.</summary>
    [Fact]
    public void TheGamesFilesAreSent_ButNotWhatTheEditorMakesOrABuildPutsBack()
    {
        Assert.Equal(
            ["assets/textures/ship.png", "packages/.gitignore", "packages/acme.tools/package.json", "scripts/Game.cs", "settings/project.json"],
            CloudBuildViewModel.FilesOf(_game));
    }

    /// <summary>
    /// Build in Cloud packs the game's files, makes a build for the platform with the editor's engine version, sends
    /// the zip to the link it is given and queues it; the project's builds are listed after.
    /// </summary>
    [Fact]
    public void ABuildIsPackedSentQueuedAndListed()
    {
        CloudBuildViewModel cloud = Cloud();
        Assert.Null(cloud.WhyNot(GamePlatform.Linux));

        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Assert.Equal("Packing the game's files", cloud.Working);
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);

        Assert.Null(cloud.Problem);
        Assert.Equal(("Linux", EngineVersion.Current), (_website.AskedPlatform, _website.AskedVersion));
        Assert.Equal(("linux64", "Linux"), _website.AskedProfile);
        Assert.Equal(["POST create", "PUT upload", "POST queue"], _website.Steps);
        using (var zip = new ZipArchive(new MemoryStream(_website.Uploaded!)))
        {
            Assert.Equal(CloudBuildViewModel.FilesOf(_game), zip.Entries.Select(entry => entry.FullName).Order(StringComparer.Ordinal));
        }

        CloudBuild queued = Assert.Single(cloud.Builds);
        Assert.Equal((Made, "linux64-1", CloudBuildState.Queued, false), (queued.Id, queued.Name, queued.State, queued.Ended));
        Assert.Equal(("linux64", "Linux"), (queued.Profile, queued.ProfileName));
    }

    /// <summary>An answer the editor cannot read, as from a website newer than it, is the problem, and nothing is left working.</summary>
    [Fact]
    public void AnAnswerTheEditorCannotReadIsTheProblem()
    {
        _website.Unreadable = true;
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null);
        Assert.EndsWith("answered with what the editor cannot read.", cloud.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// A built game downloads straight from storage and is unpacked into <c>builds/cloud-linux64</c>, in place of what
    /// was there; one this editor did not ask for waits to be asked to.
    /// </summary>
    [Fact]
    public void ABuiltGameIsDownloadedIntoTheGamesBuilds()
    {
        _website.Built = true;
        string old = Path.Combine(_game, "builds", "cloud-linux64", "stale.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(old)!);
        File.WriteAllText(old, "from before");
        CloudBuildViewModel cloud = Cloud();
        Until(cloud, () => cloud.Builds.Count == 1);
        CloudBuild built = Assert.Single(cloud.Builds);
        Assert.Equal((CloudBuildState.Succeeded, true), (built.State, built.Ended));
        for (int frame = 0; frame < 20; frame++)
        {
            cloud.Pump();
            Thread.Sleep(5);
        }

        Assert.Null(cloud.Working);
        Assert.DoesNotContain("POST download", _website.Steps);

        cloud.Download(built);
        Until(cloud, () => cloud.Working is null && cloud.Downloaded is not null);

        Assert.Null(cloud.Problem);
        Assert.Equal(Path.Combine(_game, "builds", "cloud-linux64"), cloud.Downloaded);
        Assert.Equal("the game", File.ReadAllText(Path.Combine(cloud.Downloaded!, "Space Race")));
        Assert.False(File.Exists(old));
        Assert.Equal("Downloaded into builds/cloud-linux64", cloud.Note);
    }

    /// <summary>A build asked for here is waited for, and its game downloaded by itself as soon as it is built.</summary>
    [Fact]
    public void ABuildAskedForHereIsDownloadedOnceBuilt()
    {
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);
        Assert.Equal(CloudBuildState.Queued, cloud.Builds[0].State);

        _website.Built = true;
        Until(cloud, () => cloud.Working is null && cloud.Downloaded is not null);

        Assert.Null(cloud.Problem);
        Assert.Equal(["POST create", "PUT upload", "POST queue", "POST download"], _website.Steps);
        Assert.Equal("the game", File.ReadAllText(Path.Combine(cloud.Downloaded!, "Space Race")));
    }

    /// <summary>
    /// A build removed leaves the list on this computer alone, for good: the website is not asked to remove it, it is
    /// not downloaded by itself once built, and the game opened again still leaves it out.
    /// </summary>
    [Fact]
    public void ARemovedBuildLeavesTheListHereAlone()
    {
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);

        cloud.Remove(cloud.Builds[0]);
        Assert.Empty(cloud.Builds);
        Assert.Contains(Made.ToString("D"), File.ReadAllText(CloudBuildViewModel.RemovedFile(_game)), StringComparison.Ordinal);

        _website.Built = true;
        int listed = _website.Listed;
        CloudBuildViewModel again = Cloud();
        Until(again, () => _website.Listed > listed);
        for (int frame = 0; frame < 20; frame++)
        {
            cloud.Pump();
            again.Pump();
            Thread.Sleep(5);
        }

        Assert.Empty(again.Builds);
        Assert.Empty(cloud.Builds);
        Assert.Equal(["POST create", "PUT upload", "POST queue"], _website.Steps);
    }

    /// <summary>
    /// Sending the game's files stops halfway when asked: the upload is given up, nothing is queued, and the build made
    /// for it is canceled on the website, so no machine builds half a game.
    /// </summary>
    [Fact]
    public void SendingStops_AndItsBuildIsCanceled()
    {
        _website.HoldUpload = true;
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => _website.Steps.Contains("PUT held"));
        Assert.StartsWith("Sending the game's files", cloud.Working, StringComparison.Ordinal);

        cloud.Stop();
        Until(cloud, () => cloud.Working is null);

        Assert.Null(cloud.Problem);
        Assert.Equal("Stopped before it was sent: nothing is built", cloud.Note);
        Assert.Equal(["POST create", "PUT held", "POST cancel"], _website.Steps);
    }

    /// <summary>A build's page on the website, with its whole log and its game, opens in the browser.</summary>
    [Fact]
    public void ABuildsPageOpensOnTheWebsite()
    {
        _website.Built = true;
        CloudBuildViewModel cloud = Cloud();
        Until(cloud, () => cloud.Builds.Count == 1);

        cloud.Visit(cloud.Builds[0]);
        Assert.Equal(new Uri($"https://abyss.test/account/builds/{Made:D}"), Assert.Single(_browsed));
    }

    /// <summary>
    /// What the game's Player lacks for the platform is said before anything is packed or sent: an Android app's package
    /// name; and a release key the profile signs with not on the website, which says where to sync it in a window of its
    /// own, and is built with once it is there. Linux asks for neither.
    /// </summary>
    [Fact]
    public void WhatThePlayerLacksIsSaidBeforeAnythingIsSent()
    {
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Android));
        Assert.Null(cloud.Working);
        Assert.StartsWith("The app needs a package name, which Android and Google Play know it by", cloud.Problem, StringComparison.Ordinal);
        Assert.EndsWith(".", cloud.Problem, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(_game, "settings", "player.json"), """{ "abyssPlayer": 1, "identifier": "net.example.spacerace" }""");
        var signed = new BuildProfile("android", "Android", "Android") { AndroidReleaseKey = true };
        cloud.Start(signed);
        Until(cloud, () => cloud.Working is null && cloud.KeyNeeded is not null);
        Assert.Equal(CloudBuildViewModel.KeyNeededFor(GamePlatform.Android, "Android"), cloud.KeyNeeded);
        Assert.Equal(GamePlatform.Android, cloud.KeyNeeded!.Platform);
        Assert.Null(cloud.Problem);
        Assert.Empty(_website.Steps);
        cloud.DismissKeyNeeded();
        Assert.Null(cloud.KeyNeeded);

        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);
        Assert.Null(cloud.Problem);
        Assert.Equal(["POST create", "PUT upload", "POST queue"], _website.Steps);

        // A part missing is no key; the whole of it is built with.
        _website.Secrets = [AndroidSigning.KeystoreVariable, AndroidSigning.KeystorePasswordVariable, AndroidSigning.KeyAliasVariable];
        cloud.Start(signed);
        Until(cloud, () => cloud.Working is null && cloud.KeyNeeded is not null);
        cloud.DismissKeyNeeded();
        _website.Secrets = CloudKey.NamesOf(GamePlatform.Android);
        cloud.Start(signed);
        Until(cloud, () => cloud.Working is null && _website.Steps.Count == 6);
        Assert.Null(cloud.KeyNeeded);
        Assert.Equal("Android", _website.AskedPlatform);
    }

    /// <summary>
    /// An iOS build is sent to TestFlight by the API key on the website, and asks for it first; sent, it takes Player's
    /// build number, which is raised past at once for the next build to take another.
    /// </summary>
    [Fact]
    public void AnIOSBuildNeedsTheApiKey_AndTakesPlayersBuildNumber()
    {
        File.WriteAllText(Path.Combine(_game, "settings", "player.json"), """{ "abyssPlayer": 1, "identifier": "net.example.spacerace", "ios": { "buildNumber": 7 } }""");
        CloudBuildViewModel cloud = Cloud();
        var sent = new List<(GamePlatform, int)>();
        cloud.StoreNumberSent += (profile, number) => sent.Add((BuildProfiles.PlatformOf(profile)!, number));
        cloud.Start(BuildProfiles.For(GamePlatform.IOS));
        Until(cloud, () => cloud.Working is null && cloud.KeyNeeded is not null);
        Assert.Equal(GamePlatform.IOS, cloud.KeyNeeded!.Platform);
        Assert.Empty(_website.Steps);
        Assert.Empty(sent);

        _website.Secrets = CloudKey.NamesOf(GamePlatform.IOS);
        cloud.Start(BuildProfiles.For(GamePlatform.IOS));
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);
        Assert.Equal(["POST create", "PUT upload", "POST queue"], _website.Steps);
        Assert.Equal([(GamePlatform.IOS, 7)], sent);
    }

    /// <summary>
    /// An Android build whose Build Profile uploads to Google Play needs the Google Play key on the website beside the release
    /// key, and asks for both first; sent, it takes Player's version code, raised past at once. One they do not upload
    /// takes nothing.
    /// </summary>
    [Fact]
    public void AnAndroidBuildUploadedToGooglePlayNeedsItsKey_AndTakesPlayersVersionCode()
    {
        File.WriteAllText(Path.Combine(_game, "settings", "player.json"), """{ "abyssPlayer": 1, "identifier": "net.example.spacerace", "version": "1.2.3" }""");
        var played = new BuildProfile("android", "Android", "Android") { AndroidAppBundle = true, AndroidUpload = true };
        CloudBuildViewModel cloud = Cloud();
        var sent = new List<(GamePlatform, int)>();
        cloud.StoreNumberSent += (profile, number) => sent.Add((BuildProfiles.PlatformOf(profile)!, number));

        _website.Secrets = CloudKey.NamesOf(GamePlatform.Android);
        cloud.Start(played);
        Until(cloud, () => cloud.Working is null && cloud.KeyNeeded is not null);
        Assert.Equal(CloudBuildViewModel.KeyNeededFor(GamePlatform.Android, "Android", googlePlay: true), cloud.KeyNeeded);
        Assert.Empty(_website.Steps);
        cloud.DismissKeyNeeded();

        _website.Secrets = [.. CloudKey.NamesOf(GamePlatform.Android), GooglePlayKey.Variable];
        cloud.Start(played);
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);
        Assert.Equal(["POST create", "PUT upload", "POST queue"], _website.Steps);
        Assert.Equal([(GamePlatform.Android, 10203)], sent);

        // Not uploaded: no key asked for, and no number taken.
        _website.Secrets = [];
        cloud.Start(new BuildProfile("android", "Android", "Android") { AndroidAppBundle = true });
        Until(cloud, () => cloud.Working is null && _website.Steps.Count == 6);
        Assert.Null(cloud.KeyNeeded);
        Assert.Single(sent);
    }

    /// <summary>What the website refuses is said, and nothing is left half done.</summary>
    [Fact]
    public void AWebsiteRefusalIsSaid()
    {
        _website.Refused = true;
        _website.Secrets = CloudKey.NamesOf(GamePlatform.IOS);
        File.WriteAllText(Path.Combine(_game, "settings", "player.json"), """{ "abyssPlayer": 1, "identifier": "net.example.spacerace" }""");
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.IOS));
        Until(cloud, () => cloud.Working is null && cloud.Problem is not null);
        Assert.Equal("Cloud builds for IOS are not offered yet.", cloud.Problem);
        Assert.Empty(cloud.Builds);
    }

    /// <summary>
    /// A build the account's plan refuses is asked for before anything is packed or sent, and offers the pricing page in
    /// place of a line of text; out of minutes, it offers the minutes to buy.
    /// </summary>
    [Fact]
    public void APlanRefusalOffersThePlans_BeforeAnythingIsSent()
    {
        _website.PlanRefusal = "mac-needs-pro";
        CloudBuildViewModel cloud = Cloud();
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Limit is not null);
        Assert.Equal(new CloudPlanLimit("Pro needed", "macOS and iOS cloud builds need Pro. Your plan is Free.", Minutes: false), cloud.Limit);
        Assert.Null(cloud.Problem);
        Assert.Empty(_website.Steps);

        cloud.SeePlans();
        Assert.Null(cloud.Limit);
        Assert.Equal(new Uri("https://abyss.test/pricing"), Assert.Single(_browsed));

        _website.PlanRefusal = "minutes-used-up";
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Limit is not null);
        Assert.Equal(("Out of build minutes", true), (cloud.Limit!.Title, cloud.Limit.Minutes));
        cloud.SeePlans(minutes: true);
        Assert.Equal(new Uri("https://abyss.test/pricing#minutes"), _browsed.Last());

        CloudPlanLimit team = CloudBuildViewModel.LimitOf(new SiteException("This team has 4 people.") { Code = "team-too-big" })!;
        Assert.Equal(("Team too big for Free", false), (team.Title, team.Minutes));
        Assert.Null(CloudBuildViewModel.LimitOf(new SiteException("Cloud builds for IOS are not offered yet.")));

        _website.PlanRefusal = null;
        cloud.Start(BuildProfiles.For(GamePlatform.Linux));
        Until(cloud, () => cloud.Working is null && cloud.Builds.Count == 1);
        Assert.Null(cloud.Limit);
    }

    /// <summary>Signed out, or with no online project, a build cannot be asked for, and says why.</summary>
    [Fact]
    public void NoBuildIsAskedForSignedOutOrUnlinked()
    {
        CloudBuildViewModel signedOut = Cloud(signedIn: false);
        Assert.Equal("Sign in to abyssengine.net to build there", signedOut.WhyNot(GamePlatform.Linux));

        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()) }).Write(_game);
        CloudBuildViewModel unlinked = Cloud();
        Assert.StartsWith("Link the game to an online project", unlinked.WhyNot(GamePlatform.Linux), StringComparison.Ordinal);
        unlinked.Start(BuildProfiles.For(GamePlatform.Linux));
        Assert.Null(unlinked.Working);
        Assert.Empty(_website.Steps);
    }

    private CloudBuildViewModel Cloud(bool signedIn = true)
    {
        var kept = new Kept();
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.BrowserRequested += _browsed.Enqueue;
        account.Begin();
        var services = new OnlineProjectViewModel(() => account);
        services.Open(_game);
        var cloud = new CloudBuildViewModel(() => account, services) { AskEvery = TimeSpan.FromMilliseconds(20) };
        cloud.Open(_game);
        if (signedIn)
        {
            Until(cloud, () => account.Token is not null);
        }

        cloud.Pump();
        return cloud;
    }

    private void Until(CloudBuildViewModel cloud, Func<bool> done)
    {
        // Long enough for the whole suite running beside it, which shares the thread pool the build's steps land from.
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while (true)
        {
            cloud.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, $"what was waited for did not happen; the website was asked: {string.Join(", ", _website.Steps)}");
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

    /// <summary>The website and its storage, as far as cloud builds go, answering as the real ones do.</summary>
    private sealed class Website : HttpMessageHandler
    {
        private volatile bool _queued;
        private int _listed;

        public bool Built { get; set; }

        /// <summary>Whether storage holds an upload open until the editor gives it up, as a slow line would.</summary>
        public bool HoldUpload { get; set; }

        /// <summary>How many times the project's builds were listed.</summary>
        public int Listed => Volatile.Read(ref _listed);

        public bool Refused { get; set; }

        /// <summary>Whether the website answers a build made in a shape the editor cannot read, as one newer than it might.</summary>
        public bool Unreadable { get; set; }

        /// <summary>The names of the project's secrets.</summary>
        public IReadOnlyList<string> Secrets { get; set; } = [];

        /// <summary>The limit of the account's plan the website refuses a build by, as its code; null for none.</summary>
        public string? PlanRefusal { get; set; }

        public string? AskedPlatform { get; private set; }

        public string? AskedVersion { get; private set; }

        public (string? Id, string? Name) AskedProfile { get; private set; }

        public byte[]? Uploaded { get; private set; }

        public ConcurrentQueue<string> Steps { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string builds = $"/api/v1/projects/{Rocket:D}/builds";
            string path = request.RequestUri!.AbsolutePath;
            if (request.RequestUri.Host == "storage.test")
            {
                if (request.Method == HttpMethod.Put)
                {
                    if (HoldUpload)
                    {
                        Steps.Enqueue("PUT held");
                        await Task.Delay(Timeout.Infinite, cancellationToken);
                    }

                    Uploaded = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                    Steps.Enqueue("PUT upload");
                    return new HttpResponseMessage(HttpStatusCode.OK);
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Game()) };
            }

            if (path == "/api/v1/account/tokens/current")
            {
                return Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}""");
            }

            if (request.Method == HttpMethod.Get && path == $"/api/v1/projects/{Rocket:D}/secrets")
            {
                return Json($"[{string.Join(",", Secrets.Select(name => $$"""{"name":"{{name}}","kind":"Text","size":1,"setBy":"ada","setAt":"2026-11-22T00:00:00+00:00","fingerprint":null}"""))}]");
            }

            if (request.Method == HttpMethod.Post && path == builds)
            {
                if (Refused)
                {
                    return Problem(HttpStatusCode.UnprocessableEntity, "Cloud builds for IOS are not offered yet.");
                }

                if (PlanRefusal is { } code)
                {
                    string detail = code == "minutes-used-up"
                        ? "Your 100 build minutes for November are used up. They renew on December 1."
                        : "macOS and iOS cloud builds need Pro. Your plan is Free.";
                    return new HttpResponseMessage(HttpStatusCode.Forbidden)
                    {
                        Content = new StringContent($$"""{"status":403,"title":"Plan limit","detail":"{{detail}}","code":"{{code}}","url":"https://abyss.test/pricing"}""", Encoding.UTF8, "application/problem+json"),
                    };
                }

                using JsonDocument asked = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                AskedPlatform = asked.RootElement.GetProperty("platform").GetString();
                AskedVersion = asked.RootElement.GetProperty("engineVersion").GetString();
                AskedProfile = (asked.RootElement.GetProperty("profile").GetString(), asked.RootElement.GetProperty("profileName").GetString());
                Steps.Enqueue("POST create");
                if (Unreadable)
                {
                    return Json("""{"made":{"id":1},"uploadUrl":"https://storage.test/source.zip?signed"}""", HttpStatusCode.Created);
                }

                return Json($$"""{"build":{{Build("Uploading")}},"uploadUrl":"https://storage.test/source.zip?signed","uploadExpiresAt":"2026-11-20T02:00:00+00:00"}""", HttpStatusCode.Created);
            }

            if (request.Method == HttpMethod.Post && path == $"{builds}/{Made:D}/queue")
            {
                _queued = true;
                Steps.Enqueue("POST queue");
                return Json(Build("Queued"));
            }

            if (request.Method == HttpMethod.Post && path == $"{builds}/{Made:D}/cancel")
            {
                Steps.Enqueue("POST cancel");
                return Json(Build("Canceled"));
            }

            if (request.Method == HttpMethod.Get && path == builds)
            {
                Interlocked.Increment(ref _listed);
                return Json(Built ? $"[{Build("Succeeded")}]" : _queued ? $"[{Build("Queued")}]" : "[]");
            }

            if (request.Method == HttpMethod.Post && path == $"{builds}/{Made:D}/download")
            {
                Steps.Enqueue("POST download");
                return Json("""{"url":"https://storage.test/game-linux.tar.gz?signed","expiresAt":"2026-11-20T02:00:00+00:00","fileName":"game-linux.tar.gz","sizeBytes":100}""");
            }

            return Problem(HttpStatusCode.NotFound, "You have no such project.");
        }

        private static string Build(string status) =>
            $$"""{"id":"{{Made:D}}","projectId":"{{Rocket:D}}","platform":"Linux","number":1,"name":"linux64-1","profile":"linux64","profileName":"Linux","engineVersion":"{{EngineVersion.Current}}","status":"{{status}}","createdAt":"2026-11-20T00:00:00+00:00","startedAt":null,"finishedAt":{{(status == "Succeeded" ? "\"2026-11-20T00:05:00+00:00\"" : "null")}},"note":null,"logTail":null,"outputSize":{{(status == "Succeeded" ? "100" : "null")}},"outputFile":"game-linux64.tar.gz"}""";

        /// <summary>A Linux game as a cloud build's machine packs it: a tar.gz of its folder.</summary>
        private static byte[] Game()
        {
            using var packed = new MemoryStream();
            using (var zipped = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
            using (var tar = new TarWriter(zipped))
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, "Space Race") { DataStream = new MemoryStream(Encoding.UTF8.GetBytes("the game")) };
                tar.WriteEntry(entry);
            }

            return packed.ToArray();
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

        private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
            new(status) { Content = new StringContent($$"""{"status":{{(int)status}},"detail":"{{detail}}"}""", Encoding.UTF8, "application/problem+json") };
    }
}
