using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Abyss.Editor.ViewModels;

/// <summary>How far a cloud build is, as the website says it.</summary>
public enum CloudBuildState
{
    /// <summary>Made, the game's files not uploaded yet.</summary>
    Uploading,

    /// <summary>Waiting for a machine.</summary>
    Queued,

    /// <summary>A machine is starting for it.</summary>
    Starting,

    /// <summary>Its machine is building it.</summary>
    Building,

    /// <summary>Built, its game ready to download.</summary>
    Succeeded,

    /// <summary>It did not build; its note says why.</summary>
    Failed,

    /// <summary>Stopped before it ended.</summary>
    Canceled,
}

/// <summary>One build of the game on the website's machines, as the website tells of it.</summary>
/// <param name="Id">The build.</param>
/// <param name="Platform">What it builds for, as the website names it: <c>Linux</c>, <c>Android</c>, <c>Web</c>.</param>
/// <param name="Name">What it is called, its Build Profile's id and its number among the project's builds of it: <c>windows-steam-3</c>.</param>
/// <param name="EngineVersion">The engine version whose editor builds it.</param>
/// <param name="State">How far it is.</param>
/// <param name="CreatedAt">When it was asked for.</param>
/// <param name="FinishedAt">When it ended; null while it has not.</param>
/// <param name="Note">Why it failed.</param>
/// <param name="LogTail">How its log ends, as its machine last said.</param>
/// <param name="OutputSize">How many bytes its game is, once built.</param>
/// <param name="OutputFile">What its game downloads as.</param>
public sealed record CloudBuild(
    Guid Id,
    string Platform,
    string Name,
    string EngineVersion,
    CloudBuildState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt,
    string? Note,
    string? LogTail,
    long? OutputSize,
    string OutputFile)
{
    /// <summary>The id of the game's Build Profile it builds: <c>windows-steam</c>; null for one the website made before builds were of profiles.</summary>
    public string? Profile { get; init; }

    /// <summary>What the game calls that profile: <c>Steam</c>; null where <see cref="Profile"/> is.</summary>
    public string? ProfileName { get; init; }

    /// <summary>Whether it has ended: built, failed or canceled.</summary>
    public bool Ended => State is CloudBuildState.Succeeded or CloudBuildState.Failed or CloudBuildState.Canceled;
}

/// <summary>
/// The website's cloud builds of an online project: one made and its game's files uploaded straight to storage, then
/// queued; the project's latest listed; one stopped; a built game downloaded straight from storage.
/// </summary>
public sealed partial class AbyssSite
{
    private HttpClient? _storage;

    /// <summary>Files moved straight to and from storage by the links the website signs, which take as long as they take.</summary>
    private HttpClient Storage => _storage ??= new HttpClient(_handler ?? new SocketsHttpHandler(), disposeHandler: _handler is null)
    {
        Timeout = System.Threading.Timeout.InfiniteTimeSpan,
    };

    /// <summary>The website's name of <paramref name="platform"/> for a cloud build.</summary>
    public static string CloudPlatformOf(GamePlatform platform) =>
        platform == GamePlatform.Mac ? "MacOS" : platform == GamePlatform.IOS ? "IOS" : platform.Name;

    /// <summary>Makes a build of <paramref name="project"/>'s game, of its Build Profile <paramref name="profile"/>, and the link its files are uploaded to.</summary>
    /// <param name="project">The online project.</param>
    /// <param name="platform">The profile's platform, as the website names it (<see cref="CloudPlatformOf"/>).</param>
    /// <param name="engineVersion">The engine version the game names.</param>
    /// <param name="profile">The profile, by its id, which the website's machine builds with <c>--profile</c>, and its name.</param>
    /// <param name="token">The account's.</param>
    /// <param name="cancellationToken">Stops it.</param>
    /// <exception cref="SiteException">The website refused it - <c>403</c> where cloud builds are not open to the account - or could not be reached.</exception>
    public async Task<(CloudBuild Build, Uri Upload)> CreateCloudBuildAsync(Guid project, string platform, string engineVersion, Abyss.Core.BuildProfile profile, string token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profile);
        using HttpRequestMessage request = Asking(HttpMethod.Post, $"/api/v1/projects/{project:D}/builds", token);
        request.Content = new StringContent(
            Json(writer =>
            {
                writer.WriteString("platform", platform);
                writer.WriteString("engineVersion", engineVersion);
                writer.WriteString("profile", profile.Id);
                writer.WriteString("profileName", profile.Name);
            }),
            Encoding.UTF8,
            "application/json");
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website made no build.");
        return Read(answer, root => (BuildOf(root.GetProperty("build")), new Uri(Text(root, "uploadUrl"))));
    }

    /// <summary>Uploads <paramref name="file"/> to a link the website signed, saying how many bytes have gone.</summary>
    /// <exception cref="SiteException">Storage refused it, or could not be reached.</exception>
    public async Task UploadAsync(Uri link, string file, Action<long> sent, CancellationToken cancellationToken)
    {
        await using var read = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
        using var content = new StreamContent(new Counted(read, sent), 1 << 16);
        content.Headers.ContentLength = read.Length;
        content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        using var request = new HttpRequestMessage(HttpMethod.Put, link) { Content = content };
        await MoveAsync(request, link, cancellationToken, response => Task.CompletedTask).ConfigureAwait(false);
    }

    /// <summary>Queues a build whose files are uploaded.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<CloudBuild> QueueCloudBuildAsync(Guid project, Guid build, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Post, $"/api/v1/projects/{project:D}/builds/{build:D}/queue", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website said nothing of the build.");
        return Read(answer, BuildOf);
    }

    /// <summary>The project's latest cloud builds, the newest first.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<IReadOnlyList<CloudBuild>> CloudBuildsAsync(Guid project, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Get, $"/api/v1/projects/{project:D}/builds", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website listed no builds.");
        return Read<IReadOnlyList<CloudBuild>>(answer, root => [.. root.EnumerateArray().Select(BuildOf)]);
    }

    /// <summary>Stops a build that has not ended.</summary>
    /// <exception cref="SiteException">The website refused it, or could not be reached.</exception>
    public async Task<CloudBuild> CancelCloudBuildAsync(Guid project, Guid build, string token, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = Asking(HttpMethod.Post, $"/api/v1/projects/{project:D}/builds/{build:D}/cancel", token);
        using JsonDocument answer = await SendAsync(request, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website said nothing of the build.");
        return Read(answer, BuildOf);
    }

    /// <summary>Downloads a built game into <paramref name="file"/>, saying how many bytes have come.</summary>
    /// <exception cref="SiteException">The website or storage refused it, or could not be reached.</exception>
    public async Task DownloadCloudBuildAsync(Guid project, Guid build, string token, string file, Action<long> received, CancellationToken cancellationToken)
    {
        using HttpRequestMessage asking = Asking(HttpMethod.Post, $"/api/v1/projects/{project:D}/builds/{build:D}/download", token);
        using JsonDocument answer = await SendAsync(asking, cancellationToken).ConfigureAwait(false)
            ?? throw new SiteException("The website gave no link to the game.");
        Uri link = Read(answer, root => new Uri(Text(root, "url")));

        using var request = new HttpRequestMessage(HttpMethod.Get, link);
        await MoveAsync(request, link, cancellationToken, async response =>
        {
            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var write = new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            await new Counted(body, received).CopyToAsync(write, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <summary>Sends a request to storage, and hands its answer on where it succeeded.</summary>
    private async Task MoveAsync(HttpRequestMessage request, Uri link, CancellationToken cancellationToken, Func<HttpResponseMessage, Task> received)
    {
        HttpResponseMessage response;
        try
        {
            response = await Storage.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException unreachable)
        {
            throw new SiteException($"{link.Host} cannot be reached: {unreachable.Message}", unreachable);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new SiteException($"{link.Host} answered {(int)response.StatusCode} {response.ReasonPhrase}.", response.StatusCode);
            }

            await received(response).ConfigureAwait(false);
        }
    }

    private static CloudBuild BuildOf(JsonElement build) => new(
        build.GetProperty("id").GetGuid(),
        Text(build, "platform"),
        Optional(build, "name") ?? Text(build, "platform"),
        Text(build, "engineVersion"),
        Enum.Parse<CloudBuildState>(Text(build, "status")),
        build.GetProperty("createdAt").GetDateTimeOffset(),
        build.TryGetProperty("finishedAt", out JsonElement finished) && finished.ValueKind == JsonValueKind.String ? finished.GetDateTimeOffset() : null,
        Optional(build, "note"),
        Optional(build, "logTail"),
        build.TryGetProperty("outputSize", out JsonElement size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : null,
        Text(build, "outputFile"))
    {
        Profile = Optional(build, "profile"),
        ProfileName = Optional(build, "profileName"),
    };

    /// <summary>A stream that says how many bytes have passed through it.</summary>
    private sealed class Counted(Stream inner, Action<long> passed) : Stream
    {
        private long _count;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => inner.CanSeek ? inner.Length : throw new NotSupportedException();

        public override long Position
        {
            get => _count;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Passed(inner.Read(buffer, offset, count));

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Passed(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private int Passed(int read)
        {
            _count += read;
            passed(_count);
            return read;
        }
    }
}
