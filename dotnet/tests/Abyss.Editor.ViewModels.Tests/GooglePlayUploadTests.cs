using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Abyss.Core;
using Abyss.Editor.ViewModels;

namespace Abyss.Editor.ViewModels.Tests;

/// <summary>
/// An App Bundle uploaded to Google Play as its service account: a token asked for with a JWT the account's key signs,
/// an edit made, the bundle sent in a resumable upload, the track given a release of the code Google Play took, and
/// the edit committed; a draft app's release made a draft.
/// </summary>
public sealed class GooglePlayUploadTests : IDisposable
{
    private const string Package = "net.example.spacerace";

    private readonly string _folder = Directory.CreateTempSubdirectory("abyss-play-").FullName;
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly Google _google = new();

    public void Dispose()
    {
        _rsa.Dispose();
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // A test that cannot tidy up is not a test that failed.
        }
    }

    /// <summary>The key is the account's JSON file: the environment's over Player's; a file that is not there, or not a service account's, says so.</summary>
    [Fact]
    public void TheKeyIsAServiceAccountsJsonFile()
    {
        string file = Key("play.json");
        var player = new PlayerSettings { AndroidGooglePlayKey = "play.json" };
        GooglePlayKey key = Assert.IsType<GooglePlayKey>(GooglePlayKey.For(_folder, player, out string? none, static _ => null));
        Assert.Null(none);
        Assert.Equal((file, "uploader@space-race.iam.gserviceaccount.com", "https://oauth2.example/token"), (key.KeyFile, key.ClientEmail, key.TokenUri));
        Assert.DoesNotContain("PRIVATE", key.ToString(), StringComparison.Ordinal);

        string served = Key("served.json");
        Assert.Equal(served, GooglePlayKey.For(_folder, player, out _, name => name == GooglePlayKey.Variable ? served : null)?.KeyFile);

        Assert.Null(GooglePlayKey.For(_folder, new PlayerSettings(), out string? nothing, static _ => null));
        Assert.Null(nothing);

        File.WriteAllText(Path.Combine(_folder, "user.json"), """{ "type": "authorized_user", "client_id": "x" }""");
        Assert.Null(GooglePlayKey.For(_folder, new PlayerSettings { AndroidGooglePlayKey = "user.json" }, out string? wrong, static _ => null));
        Assert.Equal($"the Google Play key {Path.Combine(_folder, "user.json")} is not a service account's JSON key", wrong);

        Assert.Null(GooglePlayKey.For(_folder, new PlayerSettings { AndroidGooglePlayKey = "gone.json" }, out string? gone, static _ => null));
        Assert.Equal($"the Google Play key {Path.Combine(_folder, "gone.json")} is not there", gone);
    }

    /// <summary>
    /// The token is asked for with a JWT for Google Play's scope that the account's key signs; the bundle is sent whole in
    /// a resumable session; the track is given a completed release of the code Google Play took, and the edit committed.
    /// </summary>
    [Fact]
    public async Task ABundleIsUploadedAndReleasedToItsTrack()
    {
        string bundle = Bundle();
        int code = await Upload(bundle, "beta");

        Assert.Equal(57, code);
        Assert.Equal(["token", "edit", "open upload", "upload", "track completed", "commit"], _google.Steps);

        string[] jwt = _google.Assertion!.Split('.');
        Assert.True(_rsa.VerifyData(Encoding.ASCII.GetBytes($"{jwt[0]}.{jwt[1]}"), FromBase64Url(jwt[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using JsonDocument claims = JsonDocument.Parse(FromBase64Url(jwt[1]));
        Assert.Equal(
            ("uploader@space-race.iam.gserviceaccount.com", GooglePlayUpload.Scope, "https://oauth2.example/token"),
            (claims.RootElement.GetProperty("iss").GetString(), claims.RootElement.GetProperty("scope").GetString(), claims.RootElement.GetProperty("aud").GetString()));
        Assert.Equal(3600, claims.RootElement.GetProperty("exp").GetInt64() - claims.RootElement.GetProperty("iat").GetInt64());

        Assert.Equal(File.ReadAllBytes(bundle), _google.Uploaded);
        Assert.Equal(new FileInfo(bundle).Length.ToString(System.Globalization.CultureInfo.InvariantCulture), _google.DeclaredLength);
        Assert.Equal("""{"track":"beta","releases":[{"versionCodes":["57"],"status":"completed"}]}""", _google.Release);
        Assert.All(_google.Tokens, token => Assert.Equal("ya29.token", token));
    }

    /// <summary>An app Google Play has not published yet takes a draft release, which the upload makes once told so.</summary>
    [Fact]
    public async Task ADraftAppGetsADraftRelease()
    {
        _google.DraftApp = true;
        Assert.Equal(57, await Upload(Bundle(), "internal"));
        Assert.Equal(["token", "edit", "open upload", "upload", "track completed", "track draft", "commit"], _google.Steps);
        Assert.Contains("\"status\":\"draft\"", _google.Release, StringComparison.Ordinal);
    }

    /// <summary>What Google Play refuses is said as it says it; a refused token too, and nothing is uploaded after.</summary>
    [Fact]
    public async Task ARefusalIsSaidAsGooglePlaySaysIt()
    {
        _google.Refusal = "The caller does not have permission";
        GooglePlayException refused = await Assert.ThrowsAsync<GooglePlayException>(() => Upload(Bundle(), "internal"));
        Assert.Equal("The caller does not have permission", refused.Message);
        Assert.Equal(["token", "edit"], _google.Steps);

        _google.Steps.Clear();
        _google.BadToken = true;
        GooglePlayException unsigned = await Assert.ThrowsAsync<GooglePlayException>(() => Upload(Bundle(), "internal"));
        Assert.Equal("Invalid JWT Signature", unsigned.Message);
        Assert.Equal(["token"], _google.Steps);
    }

    private Task<int> Upload(string bundle, string track)
    {
        GooglePlayKey key = GooglePlayKey.For(_folder, new PlayerSettings { AndroidGooglePlayKey = Path.GetFileName(Key("play.json")) }, out _, static _ => null)!;
        return new GooglePlayUpload(_google).UploadAsync(key, Package, bundle, track, CancellationToken.None);
    }

    private string Key(string name)
    {
        string file = Path.Combine(_folder, name);
        File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["type"] = "service_account",
            ["client_email"] = "uploader@space-race.iam.gserviceaccount.com",
            ["private_key"] = _rsa.ExportPkcs8PrivateKeyPem(),
            ["token_uri"] = "https://oauth2.example/token",
        }));
        return file;
    }

    private string Bundle()
    {
        string bundle = Path.Combine(_folder, "Space Race.aab");
        File.WriteAllBytes(bundle, [.. Enumerable.Range(0, 70_000).Select(at => (byte)at)]);
        return bundle;
    }

    private static byte[] FromBase64Url(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(padded + new string('=', (4 - (padded.Length % 4)) % 4));
    }

    /// <summary>Google's token service and Google Play's Developer API, as far as an upload goes, answering as they do.</summary>
    private sealed class Google : HttpMessageHandler
    {
        private const string Edit = "/androidpublisher/v3/applications/net.example.spacerace/edits";

        public ConcurrentQueue<string> Steps { get; } = new();

        public ConcurrentQueue<string> Tokens { get; } = new();

        public string? Assertion { get; private set; }

        public byte[]? Uploaded { get; private set; }

        public string? DeclaredLength { get; private set; }

        public string? Release { get; private set; }

        public bool DraftApp { get; set; }

        public bool BadToken { get; set; }

        public string? Refusal { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            if (uri.Host == "oauth2.example")
            {
                Steps.Enqueue("token");
                string form = await request.Content!.ReadAsStringAsync(cancellationToken);
                Dictionary<string, string> fields = form.Split('&').Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
                Assert.Equal("urn:ietf:params:oauth:grant-type:jwt-bearer", fields["grant_type"]);
                Assert.Null(request.Headers.Authorization);
                Assertion = fields["assertion"];
                return BadToken
                    ? Json("""{"error":"invalid_grant","error_description":"Invalid JWT Signature."}""", HttpStatusCode.BadRequest)
                    : Json("""{"access_token":"ya29.token","expires_in":3599,"token_type":"Bearer"}""");
            }

            Tokens.Enqueue(request.Headers.Authorization?.Parameter ?? "none");
            string path = uri.AbsolutePath;
            if (request.Method == HttpMethod.Post && path == Edit)
            {
                Steps.Enqueue("edit");
                return Refusal is { } refusal
                    ? Json($$$"""{"error":{"code":403,"message":"{{{refusal}}}","status":"PERMISSION_DENIED"}}""", HttpStatusCode.Forbidden)
                    : Json("""{"id":"edit-1","expiryTimeSeconds":"1795400000"}""");
            }

            if (request.Method == HttpMethod.Post && path == $"/upload{Edit}/edit-1/bundles" && uri.Query == "?uploadType=resumable")
            {
                Steps.Enqueue("open upload");
                DeclaredLength = request.Headers.GetValues("X-Upload-Content-Length").Single();
                var opened = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(string.Empty) };
                opened.Headers.Location = new Uri("https://androidpublisher.googleapis.com/upload/session/42");
                return opened;
            }

            if (request.Method == HttpMethod.Put && path == "/upload/session/42")
            {
                Steps.Enqueue("upload");
                Uploaded = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                return Json("""{"versionCode":57,"sha1":"x","sha256":"y"}""");
            }

            if (request.Method == HttpMethod.Put && path.StartsWith($"{Edit}/edit-1/tracks/", StringComparison.Ordinal))
            {
                Release = await request.Content!.ReadAsStringAsync(cancellationToken);
                bool draft = Release.Contains("\"draft\"", StringComparison.Ordinal);
                Steps.Enqueue(draft ? "track draft" : "track completed");
                return DraftApp && !draft
                    ? Json("""{"error":{"code":400,"message":"Only releases with status draft may be created on draft app.","status":"INVALID_ARGUMENT"}}""", HttpStatusCode.BadRequest)
                    : Json(Release);
            }

            if (request.Method == HttpMethod.Post && path == $"{Edit}/edit-1:commit")
            {
                Steps.Enqueue("commit");
                return Json("""{"id":"edit-1"}""");
            }

            return Json("""{"error":{"code":404,"message":"Not found"}}""", HttpStatusCode.NotFound);
        }

        private static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
