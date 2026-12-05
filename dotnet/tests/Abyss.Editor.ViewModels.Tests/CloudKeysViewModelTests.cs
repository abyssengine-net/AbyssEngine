using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// Player's Cloud Key: the release key and the App Store Connect API key on this computer told from the online
/// project's secrets by their fingerprints, and sent there by Sync, each part as the build reads it.
/// </summary>
public sealed class CloudKeysViewModelTests : IDisposable
{
    private static readonly Guid Rocket = Guid.Parse("01a1ecfa-0000-7000-8000-000000000001");

    private readonly string _game = Path.Combine(Directory.CreateTempSubdirectory("abyss-cloud-keys-").FullName, "Space Race");
    private readonly Website _website = new();
    private readonly ConcurrentQueue<Uri> _browsed = new();
    private readonly Kept _kept = new();
    private readonly AndroidSigning _signing;
    private readonly BuildProfile _android = new("android", "Android", "Android")
    {
        AndroidReleaseKey = true,
        AndroidKeystore = "keys/space.keystore",
        AndroidKeyAlias = "space",
    };

    // The profile Build Settings shows, whose key is read.
    private BuildProfile _shown;

    public CloudKeysViewModelTests()
    {
        Directory.CreateDirectory(Path.Combine(_game, "keys"));
        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()), OnlineProject = Rocket }).Write(_game);
        File.WriteAllBytes(Keystore, [0xfe, 0xed, 0xfe, 0xed, 1, 2, 3]);
        _signing = new AndroidSigning(() => _kept, static _ => null);
        _signing.SetStorePassword(Keystore, "correct horse", remember: false);
        _shown = _android;
    }

    private string Keystore => Path.Combine(_game, "keys", "space.keystore");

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

    /// <summary>The fingerprint is the website's: PBKDF2 with SHA-256, 210,000 times, salted with the project and the name, as Node works it out too.</summary>
    [Fact]
    public void TheFingerprintIsTheWebsites()
    {
        Assert.Equal(
            "z9FyOJ024a5pH7nE76+paeVnCFzZQH+xqo0cs2H7mZg=",
            CloudKey.Fingerprint(Encoding.UTF8.GetBytes("correct horse"), Rocket, AndroidSigning.KeystorePasswordVariable));
    }

    /// <summary>
    /// A release key not on the website is Missing; Sync sends the keystore as a file and the rest as text, a key with
    /// no password of its own sent the keystore's, and the website is asked again at once, so it is Same after; a
    /// password typed again is not the website's.
    /// </summary>
    [Fact]
    public void ReleaseKeyIsSentAndThenTheSame()
    {
        CloudKeysViewModel keys = Keys(askEvery: TimeSpan.FromHours(1));
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Missing);
        Assert.Null(keys.WhyNotSync(GamePlatform.Android));

        keys.Sync(GamePlatform.Android);
        Assert.Equal(CloudKeyState.Checking, keys.StateOf(GamePlatform.Android));
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Same);

        Assert.Equal(
            [
                (AndroidSigning.KeystoreVariable, "File", Convert.ToBase64String([0xfe, 0xed, 0xfe, 0xed, 1, 2, 3])),
                (AndroidSigning.KeystorePasswordVariable, "Text", Base64("correct horse")),
                (AndroidSigning.KeyAliasVariable, "Text", Base64("space")),
                (AndroidSigning.KeyPasswordVariable, "Text", Base64("correct horse")),
            ],
            _website.Sent);
        Assert.Null(keys.ProblemOf(GamePlatform.Android));

        _signing.SetStorePassword(Keystore, "battery staple", remember: false);
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Different);
    }

    /// <summary>
    /// The profile's Google Play key goes with the release key: sent as a file, and part of what the website must have the
    /// same; one that is not a service account's key cannot be sent, and says so.
    /// </summary>
    [Fact]
    public void TheGooglePlayKeyGoesWithTheReleaseKey()
    {
        string play = """{ "type": "service_account", "client_email": "uploader@space-race.iam.gserviceaccount.com", "private_key": "a key" }""";
        File.WriteAllText(Path.Combine(_game, "keys", "play.json"), play);
        _android.AndroidGooglePlayKey = "keys/play.json";
        CloudKeysViewModel keys = Keys(askEvery: TimeSpan.FromHours(1));
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Missing);
        keys.Sync(GamePlatform.Android);
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Same);
        Assert.Equal((GooglePlayKey.Variable, "File", Base64(play)), _website.Sent.Last());
        Assert.Equal(5, _website.Sent.Count);

        File.WriteAllText(Path.Combine(_game, "keys", "play.json"), """{ "type": "authorized_user" }""");
        Until(keys, GamePlatform.Android, () => keys.WhyNotSync(GamePlatform.Android) is not null);
        Assert.Equal($"The Google Play key {Path.Combine(_game, "keys", "play.json")} is not a service account's JSON key", keys.WhyNotSync(GamePlatform.Android));
    }

    /// <summary>
    /// A key on the website that is another, or only a part of one, is Different; one whose fingerprints the account
    /// may not see is Online, and only the project's owners and admins may send one.
    /// </summary>
    [Fact]
    public void AnotherKeyIsDifferent_AndAMembersIsOnline()
    {
        _website.Set(AndroidSigning.KeystorePasswordVariable, "Text", Encoding.UTF8.GetBytes("another"));
        CloudKeysViewModel keys = Keys();
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Different);

        foreach (string name in CloudKey.NamesOf(GamePlatform.Android))
        {
            _website.Set(name, "Text", Encoding.UTF8.GetBytes("another"));
        }

        _website.Role = "Member";
        CloudKeysViewModel member = Keys(asMember: true);
        Until(member, GamePlatform.Android, () => member.StateOf(GamePlatform.Android) == CloudKeyState.Online);
        Assert.Equal("Only the project's owners and admins set its secrets", member.WhyNotSync(GamePlatform.Android));
    }

    /// <summary>A key with a part missing on this computer cannot be sent, and says what is missing; signed out or unlinked, neither can.</summary>
    [Fact]
    public void AKeyMissingAPartCannotBeSent()
    {
        _android.AndroidKeyAlias = null;
        CloudKeysViewModel keys = Keys();
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Missing);
        Assert.Equal("Choose the key alias first", keys.WhyNotSync(GamePlatform.Android));
        keys.Sync(GamePlatform.Android);
        Assert.Empty(_website.Sent);

        Assert.Equal("Sign in to abyssengine.net first", Keys(signedIn: false).WhyNotSync(GamePlatform.Android));
        (ProjectStamp.Now with { Game = new AssetGuid(Guid.NewGuid()) }).Write(_game);
        Assert.StartsWith("Link the game to an online project", Keys().WhyNotSync(GamePlatform.Android), StringComparison.Ordinal);
    }

    /// <summary>A plan that keeps no secrets refuses Sync, which offers the pricing page in place of a line of text.</summary>
    [Fact]
    public void APlanRefusalOffersThePlans()
    {
        _website.Free = true;
        CloudKeysViewModel keys = Keys();
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Missing);
        keys.Sync(GamePlatform.Android);
        Until(keys, GamePlatform.Android, () => keys.Limit is not null);
        Assert.Equal(new CloudPlanLimit("Pro needed", "Project secrets need Pro. Your plan is Free.", Minutes: false), keys.Limit);
        Assert.Null(keys.ProblemOf(GamePlatform.Android));

        keys.SeePlans();
        Assert.Null(keys.Limit);
        Assert.Equal(new Uri("https://abyss.test/pricing"), _browsed.Last());
    }

    /// <summary>iOS's API key is its .p8 file and its two IDs, sent as the build reads them; a .p8 not there says so.</summary>
    [Fact]
    public void TheApiKeyIsSentAsItsFileAndIds()
    {
        File.WriteAllText(Path.Combine(_game, "keys", "AuthKey_2X9R4HXF34.p8"), "-----BEGIN PRIVATE KEY-----");
        _shown = new BuildProfile("ios", "iOS", "iOS")
        {
            IOSApiKey = "keys/AuthKey_2X9R4HXF34.p8",
            IOSApiKeyId = "2X9R4HXF34",
            IOSApiIssuer = "57246542-96fe-1a63-e053-0824d011072a",
        };
        CloudKeysViewModel keys = Keys();
        Until(keys, GamePlatform.IOS, () => keys.StateOf(GamePlatform.IOS) == CloudKeyState.Missing);
        keys.Sync(GamePlatform.IOS);
        Until(keys, GamePlatform.IOS, () => keys.StateOf(GamePlatform.IOS) == CloudKeyState.Same);
        Assert.Equal(
            [
                (AppStoreConnectKey.KeyVariable, "File", Base64("-----BEGIN PRIVATE KEY-----")),
                (AppStoreConnectKey.KeyIdVariable, "Text", Base64("2X9R4HXF34")),
                (AppStoreConnectKey.IssuerVariable, "Text", Base64("57246542-96fe-1a63-e053-0824d011072a")),
            ],
            _website.Sent);

        // Android's is not iOS's: the website has none of it, and an iOS profile shown has none to send.
        Until(keys, GamePlatform.Android, () => keys.StateOf(GamePlatform.Android) == CloudKeyState.Missing);

        _shown.IOSApiKey = "keys/AuthKey_GONE.p8";
        Until(keys, GamePlatform.IOS, () => keys.WhyNotSync(GamePlatform.IOS) is not null);
        Assert.Equal($"The App Store Connect API key {Path.Combine(_game, "keys", "AuthKey_GONE.p8")} is not there", keys.WhyNotSync(GamePlatform.IOS));
    }

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private CloudKeysViewModel Keys(bool signedIn = true, bool asMember = false, TimeSpan? askEvery = null)
    {
        var site = new AbyssSite(new Uri("https://abyss.test"), _website);
        var kept = new Kept();
        if (signedIn)
        {
            kept.Write(site.CredentialName, "abyss_pat_ada");
        }

        var account = new AccountViewModel(site, kept, "ADA-PC");
        account.BrowserRequested += _browsed.Enqueue;
        account.Begin();
        var services = new OnlineProjectViewModel(() => account);
        services.Open(_game);
        var keys = new CloudKeysViewModel(() => account, services, () => _signing, () => _shown) { AskEvery = askEvery ?? TimeSpan.FromMilliseconds(20) };
        keys.Open(_game);
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (signedIn && (account.Token is null || (asMember && services.Project is null)))
        {
            account.Pump();
            if (account.Token is not null && services.Project is null && !services.Busy)
            {
                services.Look();
            }

            services.Pump();
            Assert.True(DateTime.UtcNow < until, "the account did not sign in");
            Thread.Sleep(5);
        }

        return keys;
    }

    private static void Until(CloudKeysViewModel keys, GamePlatform platform, Func<bool> done)
    {
        DateTime until = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        while (true)
        {
            keys.Watch(platform);
            keys.Pump();
            if (done())
            {
                return;
            }

            Assert.True(DateTime.UtcNow < until, $"what was waited for did not happen; the key is {keys.StateOf(platform)}, {keys.ProblemOf(platform)}");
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

    /// <summary>The website's project secrets, as far as Cloud Key goes, answering as the real one does.</summary>
    private sealed class Website : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, (string Kind, byte[] Value)> _secrets = new();

        /// <summary>The parts sent, in the order they were: name, kind and value in base64.</summary>
        public ConcurrentQueue<(string Name, string Kind, string Value)> Sent { get; } = new();

        /// <summary>What the account may do with the project.</summary>
        public string Role { get; set; } = "Owner";

        /// <summary>Whether the project's payer is on Free, which keeps no secrets.</summary>
        public bool Free { get; set; }

        public void Set(string name, string kind, byte[] value) => _secrets[name] = (kind, value);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string secrets = $"/api/v1/projects/{Rocket:D}/secrets";
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/api/v1/account/tokens/current")
            {
                return Json("""{"id":"7b2d0c3e-0000-0000-0000-000000000001","name":"Abyss Engine on ADA-PC","userName":"ada","scopes":["Read","Acquire","Projects"],"expiresAt":"2027-10-24T00:00:00+00:00"}""");
            }

            if (path == $"/api/v1/projects/{Rocket:D}")
            {
                return Json($$"""{"id":"{{Rocket:D}}","name":"Space Race","owner":{"name":"ada","displayName":"Ada","kind":"User"},"role":"{{Role}}","lfsUsed":0}""");
            }

            if (request.Method == HttpMethod.Get && path == secrets)
            {
                bool manages = Role != "Member";
                string listed = string.Join(",", _secrets.OrderBy(each => each.Key, StringComparer.Ordinal).Select(each =>
                    $$"""{"name":"{{each.Key}}","kind":"{{each.Value.Kind}}","size":{{each.Value.Value.Length}},"setBy":"ada","setAt":"2026-11-22T00:00:00+00:00","fingerprint":{{(manages ? $"\"{CloudKey.Fingerprint(each.Value.Value, Rocket, each.Key)}\"" : "null")}}}"""));
                return Json($"[{listed}]");
            }

            if (request.Method == HttpMethod.Put && path.StartsWith(secrets + "/", StringComparison.Ordinal))
            {
                if (Free)
                {
                    return new HttpResponseMessage(HttpStatusCode.Forbidden)
                    {
                        Content = new StringContent("""{"status":403,"title":"Plan limit","detail":"Project secrets need Pro. Your plan is Free.","code":"secrets-need-pro","url":"https://abyss.test/pricing"}""", Encoding.UTF8, "application/problem+json"),
                    };
                }

                string name = Uri.UnescapeDataString(path[(secrets.Length + 1)..]);
                using JsonDocument body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                string kind = body.RootElement.GetProperty("kind").GetString()!;
                string value = body.RootElement.GetProperty("value").GetString()!;
                Sent.Enqueue((name, kind, value));
                Set(name, kind, Convert.FromBase64String(value));
                return Json($$"""{"name":"{{name}}","kind":"{{kind}}","size":1,"setBy":"ada","setAt":"2026-11-22T00:00:00+00:00","fingerprint":null}""");
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("""{"status":404,"title":"Not found","detail":"You have no such project."}""", Encoding.UTF8, "application/problem+json"),
            };
        }

        private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }
}
