using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>Why Google Play did not take an upload, as its API said it, or why it could not be asked.</summary>
public sealed class GooglePlayException : Exception
{
    /// <summary>Google Play's refusal, as a sentence's end says it.</summary>
    public GooglePlayException(string message)
        : base(message)
    {
    }

    /// <summary>Google Play's refusal, and what threw it.</summary>
    public GooglePlayException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>A refusal of nothing in particular.</summary>
    public GooglePlayException()
    {
    }
}

/// <summary>
/// Uploads an App Bundle to a track of Google Play through its Developer API, as the service account a
/// <see cref="GooglePlayKey"/> is: a token asked for with a JWT the key signs, an edit made, the bundle uploaded into it,
/// the track given a release of the bundle's version code, and the edit committed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Uploaded in one resumable session</b>, which Google Play takes for a file of any size, where its simple upload
/// is meant for small ones.
/// </para>
/// <para>
/// <b>A draft app</b>, one Google Play has not published yet, takes draft releases alone. Told so, the release is made
/// a draft, which Play Console rolls out once the app is set up there.
/// </para>
/// </remarks>
public sealed class GooglePlayUpload
{
    /// <summary>What the token is asked for: managing the developer's apps on Google Play.</summary>
    public const string Scope = "https://www.googleapis.com/auth/androidpublisher";

    /// <summary>Where Google Play's Developer API is.</summary>
    public const string Api = "https://androidpublisher.googleapis.com/androidpublisher/v3/applications/";

    /// <summary>Where its uploads go.</summary>
    public const string UploadApi = "https://androidpublisher.googleapis.com/upload/androidpublisher/v3/applications/";

    private readonly HttpClient _http;
    private readonly TimeProvider _time;

    /// <param name="handler">What sends its requests: the network unless a test says.</param>
    /// <param name="time">The clock the token's times are read from.</param>
    public GooglePlayUpload(HttpMessageHandler? handler = null, TimeProvider? time = null)
    {
        // An App Bundle of a few hundred megabytes takes longer to send than HttpClient waits by itself.
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _http.Timeout = TimeSpan.FromMinutes(30);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// Uploads <paramref name="bundle"/> to <paramref name="track"/> of the app <paramref name="package"/>, and gives the
    /// track a release of it.
    /// </summary>
    /// <returns>The version code Google Play took.</returns>
    /// <exception cref="GooglePlayException">Google Play refused it, or could not be reached.</exception>
    public async Task<int> UploadAsync(GooglePlayKey key, string package, string bundle, string track, CancellationToken stop)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrEmpty(package);
        ArgumentException.ThrowIfNullOrEmpty(bundle);
        ArgumentException.ThrowIfNullOrEmpty(track);

        string token = await TokenAsync(key, stop).ConfigureAwait(false);
        string edits = $"{Api}{Uri.EscapeDataString(package)}/edits";
        string edit;
        using (JsonDocument made = await SendAsync(HttpMethod.Post, edits, token, Json("{}"), stop).ConfigureAwait(false))
        {
            edit = Text(made.RootElement, "id");
        }

        string at = $"{edits}/{Uri.EscapeDataString(edit)}";
        int code = await UploadBundleAsync($"{UploadApi}{Uri.EscapeDataString(package)}/edits/{Uri.EscapeDataString(edit)}/bundles", bundle, token, stop).ConfigureAwait(false);
        try
        {
            await ReleaseAsync(at, track, code, "completed", token, stop).ConfigureAwait(false);
        }
        catch (GooglePlayException draft) when (draft.Message.Contains("draft app", StringComparison.OrdinalIgnoreCase))
        {
            await ReleaseAsync(at, track, code, "draft", token, stop).ConfigureAwait(false);
        }

        return code;
    }

    private async Task ReleaseAsync(string at, string track, int code, string status, string token, CancellationToken stop)
    {
        string release = $$"""{"track":"{{track}}","releases":[{"versionCodes":["{{code}}"],"status":"{{status}}"}]}""";
        (await SendAsync(HttpMethod.Put, $"{at}/tracks/{Uri.EscapeDataString(track)}", token, Json(release), stop).ConfigureAwait(false)).Dispose();
        (await SendAsync(HttpMethod.Post, $"{at}:commit", token, null, stop).ConfigureAwait(false)).Dispose();
    }

    /// <summary>A token for <see cref="Scope"/>, asked for with a JWT the service account's key signs.</summary>
    private async Task<string> TokenAsync(GooglePlayKey key, CancellationToken stop)
    {
        long now = _time.GetUtcNow().ToUnixTimeSeconds();
        using var claims = new MemoryStream();
        using (var writer = new Utf8JsonWriter(claims))
        {
            writer.WriteStartObject();
            writer.WriteString("iss", key.ClientEmail);
            writer.WriteString("scope", Scope);
            writer.WriteString("aud", key.TokenUri);
            writer.WriteNumber("iat", now);
            writer.WriteNumber("exp", now + 3600);
            writer.WriteEndObject();
        }

        string signed = $"{Base64Url("""{"alg":"RS256","typ":"JWT"}"""u8)}.{Base64Url(claims.ToArray())}";
        byte[] signature;
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(key.PrivateKey);
            signature = rsa.SignData(Encoding.ASCII.GetBytes(signed), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }
        catch (Exception unread) when (unread is CryptographicException or ArgumentException)
        {
            throw new GooglePlayException($"the private key in {key.KeyFile} could not be read", unread);
        }

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
            ["assertion"] = $"{signed}.{Base64Url(signature)}",
        });
        using JsonDocument answer = await SendAsync(HttpMethod.Post, key.TokenUri, null, form, stop).ConfigureAwait(false);
        return Text(answer.RootElement, "access_token");
    }

    /// <summary>Sends the bundle in a resumable session: one request opens it, and the next sends the whole file.</summary>
    private async Task<int> UploadBundleAsync(string bundles, string bundle, string token, CancellationToken stop)
    {
        long size = new FileInfo(bundle).Length;
        Uri session;
        using (var opening = new HttpRequestMessage(HttpMethod.Post, $"{bundles}?uploadType=resumable"))
        {
            opening.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            opening.Headers.Add("X-Upload-Content-Type", "application/octet-stream");
            opening.Headers.Add("X-Upload-Content-Length", size.ToString(System.Globalization.CultureInfo.InvariantCulture));
            opening.Content = Json("{}");
            using HttpResponseMessage opened = await Send(opening, stop).ConfigureAwait(false);
            string body = await opened.Content.ReadAsStringAsync(stop).ConfigureAwait(false);
            if (!opened.IsSuccessStatusCode || opened.Headers.Location is not { } location)
            {
                throw new GooglePlayException(ErrorOf(body, opened.StatusCode));
            }

            session = location;
        }

        await using FileStream file = File.OpenRead(bundle);
        using var content = new StreamContent(file);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using JsonDocument uploaded = await SendAsync(HttpMethod.Put, session.ToString(), token, content, stop).ConfigureAwait(false);
        return uploaded.RootElement.TryGetProperty("versionCode", out JsonElement code) && code.TryGetInt32(out int taken)
            ? taken
            : throw new GooglePlayException("Google Play did not say which version code it took");
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string url, string? token, HttpContent? content, CancellationToken stop)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        using HttpResponseMessage response = await Send(request, stop).ConfigureAwait(false);
        string body = await response.Content.ReadAsStringAsync(stop).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new GooglePlayException(ErrorOf(body, response.StatusCode));
        }

        try
        {
            return JsonDocument.Parse(body.Length == 0 ? "{}" : body);
        }
        catch (JsonException unread)
        {
            throw new GooglePlayException("Google Play's answer could not be read", unread);
        }
    }

    private async Task<HttpResponseMessage> Send(HttpRequestMessage request, CancellationToken stop)
    {
        try
        {
            return await _http.SendAsync(request, stop).ConfigureAwait(false);
        }
        catch (HttpRequestException unreached)
        {
            throw new GooglePlayException($"Google Play could not be reached: {unreached.Message}", unreached);
        }
        catch (TaskCanceledException timedOut) when (!stop.IsCancellationRequested)
        {
            throw new GooglePlayException("Google Play did not answer in time", timedOut);
        }
    }

    /// <summary>What Google said went wrong: its API's <c>error.message</c>, or its token service's <c>error_description</c>.</summary>
    private static string ErrorOf(string body, HttpStatusCode status)
    {
        try
        {
            using JsonDocument error = JsonDocument.Parse(body);
            JsonElement root = error.RootElement;
            if (root.TryGetProperty("error", out JsonElement said))
            {
                if (said.ValueKind == JsonValueKind.Object && said.TryGetProperty("message", out JsonElement message) && message.GetString() is { Length: > 0 } text)
                {
                    return text.TrimEnd('.');
                }

                if (root.TryGetProperty("error_description", out JsonElement description) && description.GetString() is { Length: > 0 } described)
                {
                    return described.TrimEnd('.');
                }
            }
        }
        catch (JsonException)
        {
            // Not Google's JSON: its status says what there is to say.
        }

        return $"Google Play answered {(int)status} {status}";
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.GetString() is { Length: > 0 } text
            ? text
            : throw new GooglePlayException($"Google Play's answer has no {name}");

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    private static string Base64Url(ReadOnlySpan<byte> bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
