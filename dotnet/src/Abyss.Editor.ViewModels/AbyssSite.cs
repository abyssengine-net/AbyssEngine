using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The Abyss Engine website, abyssengine.net, which the editor signs in through and, signed in, asks of what the
/// account has.
/// </summary>
/// <remarks>
/// <para>
/// <b>Another site for trying the website out</b>, a backend run on this computer, is named by the environment
/// variable <c>ABYSS_SITE</c> (<see cref="FromEnvironment"/>); each site has its own sign-in
/// (<see cref="CredentialName"/>).
/// </para>
/// <para>
/// <b>Read as JSON documents</b>, not into types through reflection, which the editor's ahead-of-time compiled parts
/// do without.
/// </para>
/// </remarks>
public sealed partial class AbyssSite
{
    /// <summary>The website itself.</summary>
    public static readonly Uri Default = new("https://abyssengine.net");

    private readonly HttpMessageHandler? _handler;
    private HttpClient? _client;

    /// <param name="address">Where the website is: its origin.</param>
    /// <param name="handler">What sends its requests; the platform's own when null, a test's stand-in otherwise.</param>
    public AbyssSite(Uri address, HttpMessageHandler? handler = null)
    {
        ArgumentNullException.ThrowIfNull(address);
        Address = new Uri(address.GetLeftPart(UriPartial.Authority));
        _handler = handler;
    }

    /// <summary>The website's origin.</summary>
    public Uri Address { get; }

    /// <summary>
    /// The name the computer's sign-in to this website is kept under in the platform's secret store, which the Hub
    /// and every editor version know: <c>AbyssEngine:</c> and the website's origin, <c>AbyssEngine:https://abyssengine.net</c>.
    /// </summary>
    public string CredentialName => $"AbyssEngine:{Address.GetLeftPart(UriPartial.Authority)}";

    /// <summary>The website the environment names (<c>ABYSS_SITE</c>), or <see cref="Default"/>.</summary>
    public static AbyssSite FromEnvironment() =>
        new(Uri.TryCreate(Environment.GetEnvironmentVariable("ABYSS_SITE"), UriKind.Absolute, out Uri? named)
            && (named.Scheme == Uri.UriSchemeHttps || named.Scheme == Uri.UriSchemeHttp)
                ? named
                : Default);

    /// <summary>A page of the website, at its path.</summary>
    public Uri Page(string path) => new(Address, path);

    /// <summary>
    /// The website's page where the user says yes to the editor on this computer, which sends the browser to
    /// <paramref name="redirect"/> with a code and <paramref name="state"/>.
    /// </summary>
    public Uri AuthorizeAddress(Uri redirect, string challenge, string state, string device)
    {
        string query = string.Join('&',
            Pair("redirect_uri", redirect.AbsoluteUri),
            Pair("code_challenge", challenge),
            Pair("code_challenge_method", "S256"),
            Pair("state", state),
            Pair("device", device),
            Pair("app", "editor"));
        return new Uri(Address, "/authorize-app?" + query);

        static string Pair(string name, string value) => $"{name}={Uri.EscapeDataString(value)}";
    }

    /// <summary>The access token of the computer, for the code the website sent, with the secret behind its challenge.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<SiteToken> ExchangeAsync(string code, string verifier, Uri redirect, CancellationToken cancellationToken)
    {
        string body = Json(writer =>
        {
            writer.WriteString("code", code);
            writer.WriteString("verifier", verifier);
            writer.WriteString("redirectUri", redirect.AbsoluteUri);
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/app-token")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website did not give the editor its sign-in.");
        return Read(answer, root => new SiteToken(Text(root, "token"), Text(root, "userName"), Text(root, "name"), root.GetProperty("expiresAt").GetDateTimeOffset()));
    }

    /// <summary>Whom a token signs in as, or null when the website no longer takes it: revoked, expired or unknown.</summary>
    /// <exception cref="SiteException">The website refused to say, or could not be reached.</exception>
    public async Task<SignedInAs?> WhoAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/account/tokens/current");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using JsonDocument? answer = await SendAsync(request, cancellationToken, unauthorized: true).ConfigureAwait(false);
        return answer is null ? null : Read(answer, root => new SignedInAs(Text(root, "userName"), Text(root, "name"), root.GetProperty("expiresAt").GetDateTimeOffset()));
    }

    /// <summary>Revokes a token, signing the computer out; one the website no longer takes is out already.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task SignOutAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/v1/account/tokens/current");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        (await SendAsync(request, cancellationToken, unauthorized: true).ConfigureAwait(false))?.Dispose();
    }

    /// <summary>
    /// Sends a request, and reads its answer: null for one with no body, and for <c>401</c> where
    /// <paramref name="unauthorized"/> says that is an answer too.
    /// </summary>
    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken, bool unauthorized = false)
    {
        HttpResponseMessage response;
        try
        {
            response = await Client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException unreachable)
        {
            throw new SiteException($"{Address.Host} cannot be reached: {unreachable.Message}", unreachable);
        }
        catch (TaskCanceledException late) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SiteException($"{Address.Host} did not answer.", late);
        }

        using (response)
        {
            if (unauthorized && response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return null;
            }

            byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SiteException(DetailOf(body) ?? $"{Address.Host} answered {(int)response.StatusCode} {response.ReasonPhrase}.", response.StatusCode)
                {
                    Code = TextOf(body, "code"),
                };
            }

            try
            {
                return body.Length == 0 ? null : JsonDocument.Parse(body);
            }
            catch (JsonException unreadable)
            {
                throw new SiteException($"{Address.Host} answered with what the editor cannot read.", unreadable);
            }
        }
    }

    private HttpClient Client => _client ??= new HttpClient(_handler ?? new SocketsHttpHandler(), disposeHandler: _handler is null)
    {
        BaseAddress = Address,
        Timeout = TimeSpan.FromSeconds(30),
        DefaultRequestHeaders = { { "User-Agent", $"AbyssEditor/{typeof(AbyssSite).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0"}" } },
    };

    /// <summary>What a problem the website answered with says (RFC 9457's <c>detail</c>), if it is one.</summary>
    private static string? DetailOf(byte[] body) => TextOf(body, "detail");

    /// <summary>A text member of a refusal's problem details, such as its <c>detail</c>; null where it has none.</summary>
    private static string? TextOf(byte[] body, string member)
    {
        try
        {
            using JsonDocument problem = JsonDocument.Parse(body);
            return problem.RootElement.ValueKind == JsonValueKind.Object
                && problem.RootElement.TryGetProperty(member, out JsonElement value)
                && value.ValueKind == JsonValueKind.String
                    ? value.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What <paramref name="read"/> makes of an answer; a <see cref="SiteException"/> where the answer is not the
    /// shape it reads, as from a website newer or older than the editor.
    /// </summary>
    private T Read<T>(JsonDocument answer, Func<JsonElement, T> read)
    {
        try
        {
            return read(answer.RootElement);
        }
        catch (Exception unread) when (unread is InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new SiteException($"{Address.Host} answered with what the editor cannot read.", unread);
        }
    }

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : throw new SiteException($"The website's answer has no {name}.");

    private static string Json(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}

/// <summary>The computer's access token, as the website gave it: the token itself, whom it signs in as, its name and when it ends.</summary>
public sealed record SiteToken(string Token, string UserName, string Name, DateTimeOffset ExpiresAt);

/// <summary>Whom a token signs in as, its name and when it ends.</summary>
public sealed record SignedInAs(string UserName, string TokenName, DateTimeOffset ExpiresAt);

/// <summary>The website refused what was asked, saying why, or could not be reached.</summary>
public sealed class SiteException : Exception
{
    /// <summary>Says why.</summary>
    public SiteException(string message)
        : base(message)
    {
    }

    /// <summary>Says why, and what went wrong under it.</summary>
    public SiteException(string message, Exception inner)
        : base(message, inner)
    {
    }

    /// <summary>Says why the website refused it, with what it answered.</summary>
    public SiteException(string message, HttpStatusCode status)
        : base(message)
    {
        Status = status;
    }

    /// <summary>What the website answered, where it answered: <c>404</c> for what the account has none of, <c>403</c> for what its token may not do; null where it could not be reached.</summary>
    public HttpStatusCode? Status { get; }

    /// <summary>Which limit of the account's plan refused it, such as <c>minutes-used-up</c>; null for a refusal of another kind.</summary>
    public string? Code { get; init; }
}
