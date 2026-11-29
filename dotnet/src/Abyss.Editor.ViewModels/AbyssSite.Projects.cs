using System.Net;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>
/// The website's online projects, as Project Settings' Services page asks it: the account's and its teams', one by
/// its id, a new one made, and the teams the account may make one for.
/// </summary>
public sealed partial class AbyssSite
{
    /// <summary>The account's online projects, its own and then its teams'.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<IReadOnlyList<OnlineProject>> ProjectsAsync(string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, "/api/v1/projects", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no projects.");
        return Read<IReadOnlyList<OnlineProject>>(answer, root => [.. root.EnumerateArray().Select(ProjectOf)]);
    }

    /// <summary>The online project <paramref name="id"/>; null where the account has none so: not its own nor its team's, or removed.</summary>
    /// <exception cref="SiteException">The website refused it otherwise, or could not be reached.</exception>
    public async Task<OnlineProject?> ProjectAsync(Guid id, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, $"/api/v1/projects/{id:D}", token);
        try
        {
            using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
                ?? throw new SiteException($"The website said nothing of the project {id:D}.");
            return Read(answer, ProjectOf);
        }
        catch (SiteException missing) when (missing.Status == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    /// <summary>Makes an online project of the account's own or, for <paramref name="team"/>, of a team it owns or administers.</summary>
    /// <exception cref="SiteException">
    /// The website refused it - <c>403</c> where the computer signed in before its sign-in made projects - or could not be reached.
    /// </exception>
    public async Task<OnlineProject> CreateProjectAsync(string name, string? team, string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        using HttpRequestMessage request = Asking(HttpMethod.Post, "/api/v1/projects", token);
        request.Content = new StringContent(
            Json(writer =>
            {
                writer.WriteString("name", name.Trim());
                if (team is { Length: > 0 })
                {
                    writer.WriteString("team", team);
                }
            }),
            Encoding.UTF8,
            "application/json");
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website did not say what it made.");
        return Read(answer, ProjectOf);
    }

    /// <summary>The teams the account owns or administers, each a team an online project may be made for.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<IReadOnlyList<SiteTeam>> TeamsAsync(string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, "/api/v1/projects/teams", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no teams.");
        return Read<IReadOnlyList<SiteTeam>>(answer, root => [.. root.EnumerateArray().Select(team => new SiteTeam(Text(team, "name"), Text(team, "displayName")))]);
    }

    /// <summary>Whether the website's Git LFS storage is open to the account, and how much it keeps.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<SiteLfsStorage> LfsStorageAsync(string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, "/api/v1/projects/lfs", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website said nothing of its Git LFS storage.");
        return Read(answer, root => new SiteLfsStorage(
            root.TryGetProperty("open", out JsonElement open) && open.ValueKind == JsonValueKind.True,
            Number(root, "projectQuota"),
            Number(root, "fileMaxSize")));
    }

    /// <summary>Where git-lfs keeps the large files of the online project <paramref name="id"/>, as a game's <c>.lfsconfig</c> names it.</summary>
    public Uri LfsAddress(Guid id) => new(Address, $"/api/v1/projects/{id:D}/lfs");

    private static OnlineProject ProjectOf(JsonElement root)
    {
        JsonElement owner = root.GetProperty("owner");
        return new OnlineProject(
            root.GetProperty("id").GetGuid(),
            Text(root, "name"),
            Text(owner, "name"),
            Text(owner, "displayName"),
            Optional(owner, "kind") == "Team",
            Text(root, "role"),
            Number(root, "lfsUsed"));
    }

    private static long Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.Number ? value.GetInt64() : 0;
}

/// <summary>An online project, as the website tells the account of it.</summary>
/// <param name="Id">Its id, which <c>settings/project.json</c> links a game to it by.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Owner">Whose it is: the account's user name, or the team's name.</param>
/// <param name="OwnerDisplayName">What the website shows its owner as.</param>
/// <param name="Team">Whether it is a team's, which its members use.</param>
/// <param name="Role">What the account may do with it: Owner, Admin or Member.</param>
/// <param name="LfsUsed">How many bytes its Git LFS storage on the website keeps.</param>
public sealed record OnlineProject(Guid Id, string Name, string Owner, string OwnerDisplayName, bool Team, string Role, long LfsUsed = 0);

/// <summary>A team the account owns or administers, by its name and what the website shows it as.</summary>
public sealed record SiteTeam(string Name, string DisplayName);

/// <summary>The website's Git LFS storage, as the account may use it.</summary>
/// <param name="Open">Whether it is open to the account.</param>
/// <param name="ProjectQuota">How many bytes one project keeps at most.</param>
/// <param name="FileMaxSize">How many bytes one file is at most.</param>
public sealed record SiteLfsStorage(bool Open, long ProjectQuota, long FileMaxSize);
