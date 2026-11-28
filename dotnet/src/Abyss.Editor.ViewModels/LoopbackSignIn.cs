using System.Buffers.Text;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// One sign-in through the website, as RFC 8252 has a native app do it: a secret of its own, whose SHA-256 the
/// website is shown (PKCE, RFC 7636); a port on the loopback address, listened on until the browser comes back to
/// it with a code; and a state, which the browser must bring back too.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only the computer itself reaches the port</b>, and only for as long as the sign-in waits. The code is no use
/// without the secret, which never leaves the editor until it asks for its token.
/// </para>
/// <para>
/// <b>A plain socket, not <c>HttpListener</c></b>: on Windows that goes through http.sys, which takes an address
/// from a user who is not an administrator only once it is reserved for them. The browser's one request is read as
/// far as its first line, which says everything: <c>GET /signed-in?code=...&amp;state=... HTTP/1.1</c>.
/// </para>
/// <para>
/// <b>Whatever else reaches the port is answered and waited past</b>: the browser asking for an icon, a request
/// with another state. Only the code with this sign-in's state, or the website saying the user said no, ends it.
/// </para>
/// </remarks>
internal sealed class LoopbackSignIn : IDisposable
{
    /// <summary>The path the browser is sent back to.</summary>
    public const string Path = "/signed-in";

    /// <summary>How much of a request is read, at most, and for how long.</summary>
    private const int Most = 8192;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly TcpListener _listener;

    private LoopbackSignIn(TcpListener listener)
    {
        _listener = listener;
        Verifier = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        Challenge = ChallengeOf(Verifier);
        State = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        RedirectUri = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}{Path}");
    }

    /// <summary>The secret, 43 characters of base64url, shown to the website only for the token.</summary>
    public string Verifier { get; }

    /// <summary>The secret's SHA-256 in base64url, which the website's page is opened with.</summary>
    public string Challenge { get; }

    /// <summary>What the browser must bring back with the code, so a code another sign-in was given is not taken.</summary>
    public string State { get; }

    /// <summary>Where the browser is sent back to: the port listened on, on the loopback address.</summary>
    public Uri RedirectUri { get; }

    /// <summary>Starts listening, on a port the platform picks.</summary>
    /// <exception cref="SocketException">No port could be listened on.</exception>
    public static LoopbackSignIn Start()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return new LoopbackSignIn(listener);
    }

    /// <summary>The base64url SHA-256 of a verifier: its challenge, as RFC 7636 has it (<c>S256</c>).</summary>
    public static string ChallengeOf(string verifier) =>
        Base64Url.EncodeToString(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    /// <summary>The code the browser comes back with, once it brings this sign-in's state.</summary>
    /// <exception cref="SignInRefusedException">The user said no on the website.</exception>
    /// <exception cref="OperationCanceledException">The sign-in was given up first.</exception>
    public async Task<string> CodeAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            using TcpClient client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            using NetworkStream stream = client.GetStream();
            using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            reading.CancelAfter(Patience);

            string? target;
            try
            {
                target = await TargetAsync(stream, reading.Token).ConfigureAwait(false);
            }
            catch (Exception lost) when (lost is IOException or SocketException || (lost is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                continue;
            }

            if (target is null || !target.StartsWith(Path, StringComparison.Ordinal) || (target.Length > Path.Length && target[Path.Length] != '?'))
            {
                await AnswerAsync(stream, HttpStatusCode.NotFound, "Not here", "Nothing is here.", cancellationToken).ConfigureAwait(false);
                continue;
            }

            Dictionary<string, string> query = QueryOf(target[Path.Length..]);
            if (!query.TryGetValue("state", out string? state) || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(state), Encoding.ASCII.GetBytes(State)))
            {
                await AnswerAsync(stream, HttpStatusCode.BadRequest, "Not this sign-in", "This is not the sign-in the editor started. Start signing in again from the editor.", cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (query.TryGetValue("code", out string? code) && code.Length > 0)
            {
                await AnswerAsync(stream, HttpStatusCode.OK, "Signed in", "Abyss Engine is signed in on this computer. You can close this tab and go back to the editor.", cancellationToken).ConfigureAwait(false);
                return code;
            }

            await AnswerAsync(stream, HttpStatusCode.OK, "Not signed in", "Signing in was cancelled. You can close this tab.", cancellationToken).ConfigureAwait(false);
            throw new SignInRefusedException(query.GetValueOrDefault("error") ?? "access_denied");
        }
    }

    public void Dispose() => _listener.Stop();

    /// <summary>The target of a request's first line, <c>GET /signed-in?... HTTP/1.1</c>; null for one that is not a GET.</summary>
    private static async Task<string?> TargetAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[Most];
        int read = 0;
        while (read < buffer.Length)
        {
            int got = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (got == 0)
            {
                break;
            }

            read += got;
            if (Array.IndexOf(buffer, (byte)'\n', 0, read) >= 0)
            {
                break;
            }
        }

        string first = Encoding.ASCII.GetString(buffer, 0, read).Split('\n')[0].TrimEnd('\r');
        string[] parts = first.Split(' ');
        return parts is ["GET", { } target, ..] ? target : null;
    }

    private static Dictionary<string, string> QueryOf(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=');
            string name = Unescape(equals < 0 ? pair : pair[..equals]);
            values.TryAdd(name, equals < 0 ? string.Empty : Unescape(pair[(equals + 1)..]));
        }

        return values;

        static string Unescape(string text) => Uri.UnescapeDataString(text.Replace('+', ' '));
    }

    /// <summary>Answers the browser with a page of its own, in the website's dark, and closes.</summary>
    private static async Task AnswerAsync(NetworkStream stream, HttpStatusCode status, string title, string text, CancellationToken cancellationToken)
    {
        string page = $"""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="color-scheme" content="dark"><title>{title} · Abyss Engine</title></head>
            <body style="margin:0;min-height:100vh;display:grid;place-items:center;background:#0b0c10;color:#e8e9ee;font:16px/1.5 system-ui,-apple-system,'Segoe UI',sans-serif">
            <main style="max-width:28rem;padding:2rem;text-align:center"><h1 style="font-size:1.5rem;margin:0 0 .5rem">{title}</h1><p style="margin:0;color:#a3a6b3">{text}</p></main>
            </body></html>
            """;
        byte[] body = Encoding.UTF8.GetBytes(page);
        string head = $"HTTP/1.1 {(int)status} {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\n"
            + "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
        try
        {
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception lost) when (lost is IOException or SocketException)
        {
            // The browser went: nothing to tell it.
        }
    }
}

/// <summary>The user said no to the editor on the website, or the website said why it would not sign it in.</summary>
public sealed class SignInRefusedException : Exception
{
    /// <summary>What the website said, as OAuth says it: <c>access_denied</c> for a no.</summary>
    public SignInRefusedException(string error)
        : base(error == "access_denied" ? "Signing in was cancelled on the website." : $"The website would not sign the editor in: {error}.")
    {
        Error = error;
    }

    /// <summary>What the website said.</summary>
    public string Error { get; }
}
