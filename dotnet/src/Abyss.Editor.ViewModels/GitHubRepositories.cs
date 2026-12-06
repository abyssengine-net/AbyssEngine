using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// GitHub, as Version Control's Publish to GitHub reaches it: the accounts the computer's GitHub sign-in may make a
/// repository for, and one made. It signs in with the computer's own sign-in, the one git pushes with (<c>git
/// credential fill</c> for github.com), so it keeps nothing of its own.
/// </summary>
/// <param name="token">GitHub's token for the computer's sign-in, as git's credential helper gives it; null where it has none.</param>
/// <param name="handler">What sends the requests: the network's, unless a test says.</param>
public sealed partial class GitHubRepositories(Func<CancellationToken, Task<string?>> token, HttpMessageHandler? handler = null)
{
    /// <summary>GitHub's API.</summary>
    public static readonly Uri Api = new("https://api.github.com/");

    /// <summary>The most characters GitHub takes in a repository's name.</summary>
    public const int NameLimit = 100;

    private readonly HttpClient _http = new(handler ?? new HttpClientHandler(), disposeHandler: handler is null)
    {
        Timeout = TimeSpan.FromSeconds(60),
    };

    /// <summary>What is wrong with <paramref name="name"/> as a repository's, GitHub's rules; null where it takes it.</summary>
    public static string? WhyNotName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Length == 0 ? "Type the repository's name"
            : name.Length > NameLimit ? $"GitHub takes {NameLimit} characters at most"
            : name is "." or ".." || !NamePattern().IsMatch(name) ? "GitHub takes letters, digits, hyphens, underscores and dots"
            : null;
    }

    /// <summary>A name GitHub takes made of a game's folder's: what it does not take turned into hyphens.</summary>
    public static string NameFor(string folder)
    {
        string name = NotName().Replace(Path.GetFileName(folder.TrimEnd('/', '\\')), "-").Trim('-');
        name = name.Length > NameLimit ? name[..NameLimit] : name;
        return name is "" or "." or ".." ? "game" : name;
    }

    /// <summary>The accounts a repository can be made for: the one signed in, then the organizations it is in.</summary>
    /// <exception cref="GitHubException">There is no sign-in, GitHub refused it, or it could not be reached.</exception>
    public async Task<GitHubOwners> OwnersAsync(CancellationToken cancellationToken)
    {
        string signedIn = await TokenAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument user = await SendAsync(HttpMethod.Get, "user", signedIn, null, cancellationToken).ConfigureAwait(false);
        using JsonDocument orgs = await SendAsync(HttpMethod.Get, "user/orgs?per_page=100", signedIn, null, cancellationToken).ConfigureAwait(false);
        return new GitHubOwners(
            user.RootElement.GetProperty("login").GetString()!,
            [.. orgs.RootElement.EnumerateArray().Select(org => org.GetProperty("login").GetString()!).Order(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>Makes an empty repository for <paramref name="owner"/>; the address it is pushed to.</summary>
    /// <param name="owner">The account it is made for: the one signed in, or one of its organizations.</param>
    /// <param name="organization">Whether <paramref name="owner"/> is an organization.</param>
    /// <param name="name">Its name, one <see cref="WhyNotName"/> takes.</param>
    /// <param name="isPrivate">Whether only those given it see it.</param>
    /// <param name="cancellationToken">Stops the asking.</param>
    /// <exception cref="GitHubException">There is no sign-in, or GitHub refused it - a name taken - or could not be reached.</exception>
    public async Task<Uri> CreateAsync(string owner, bool organization, string name, bool isPrivate, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        if (WhyNotName(name) is { } why)
        {
            throw new GitHubException(why);
        }

        string signedIn = await TokenAsync(cancellationToken).ConfigureAwait(false);
        string body;
        using (var written = new MemoryStream())
        {
            using (var writer = new Utf8JsonWriter(written))
            {
                writer.WriteStartObject();
                writer.WriteString("name", name);
                writer.WriteBoolean("private", isPrivate);
                writer.WriteBoolean("auto_init", false);
                writer.WriteEndObject();
            }

            body = Encoding.UTF8.GetString(written.ToArray());
        }

        string path = organization ? $"orgs/{Uri.EscapeDataString(owner)}/repos" : "user/repos";
        using JsonDocument made = await SendAsync(HttpMethod.Post, path, signedIn, body, cancellationToken).ConfigureAwait(false);
        return new Uri(made.RootElement.GetProperty("clone_url").GetString()!);
    }

    private async Task<string> TokenAsync(CancellationToken cancellationToken) =>
        await token(cancellationToken).ConfigureAwait(false) is { Length: > 0 } signedIn
            ? signedIn
            : throw new GitHubException("This computer is not signed in to GitHub: push to a GitHub repository once with git, which keeps the sign-in, then try again");

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, string signedIn, string? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(Api, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", signedIn);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("AbyssEngine", "1.0"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException unreachable)
        {
            throw new GitHubException($"GitHub cannot be reached: {unreachable.Message}");
        }
        catch (TaskCanceledException late) when (!cancellationToken.IsCancellationRequested)
        {
            throw new GitHubException($"GitHub did not answer: {late.Message}");
        }

        using (response)
        {
            byte[] answer = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new GitHubException(Refusal(response.StatusCode, answer));
            }

            try
            {
                return JsonDocument.Parse(answer);
            }
            catch (JsonException unread)
            {
                throw new GitHubException($"GitHub answered with what the editor cannot read: {unread.Message}");
            }
        }
    }

    /// <summary>What GitHub's refusal says: its own message, and the first error's where it names one, as a name already taken.</summary>
    private static string Refusal(HttpStatusCode status, byte[] answer)
    {
        if (status == HttpStatusCode.Unauthorized)
        {
            return "GitHub refused this computer's sign-in: push to a GitHub repository once with git to sign in again, then try again";
        }

        try
        {
            using JsonDocument refused = JsonDocument.Parse(answer);
            string? said = refused.RootElement.TryGetProperty("message", out JsonElement message) ? message.GetString() : null;
            string? first = refused.RootElement.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Array
                ? errors.EnumerateArray().Select(error => error.TryGetProperty("message", out JsonElement each) ? each.GetString() : null).FirstOrDefault(each => each is not null)
                : null;
            return first is not null ? $"GitHub refused it: {first}" : $"GitHub refused it: {said ?? status.ToString()}";
        }
        catch (JsonException)
        {
            return $"GitHub refused it: {(int)status} {status}";
        }
    }

    [GeneratedRegex(@"^[A-Za-z0-9._-]+$")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"[^A-Za-z0-9._-]+")]
    private static partial Regex NotName();
}

/// <summary>The accounts a repository can be made for on GitHub.</summary>
/// <param name="User">The account signed in.</param>
/// <param name="Organizations">The organizations it is in, by name.</param>
public sealed record GitHubOwners(string User, IReadOnlyList<string> Organizations);

/// <summary>GitHub refused what was asked, saying why, or could not be reached.</summary>
public sealed class GitHubException : Exception
{
    /// <summary>A refusal saying <paramref name="message"/>.</summary>
    public GitHubException(string message)
        : base(message)
    {
    }

    /// <summary>A refusal saying nothing more.</summary>
    public GitHubException()
    {
    }

    /// <summary>A refusal saying <paramref name="message"/>, from <paramref name="inner"/>.</summary>
    public GitHubException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
