using System.Net;
using System.Text.Json;
using Abyss.Analytics.GameAnalytics;

namespace Abyss.Analytics.Tests;

/// <summary>A service that keeps what it is told, one line each, in order.</summary>
internal sealed class FakeService(string name = "Fake", bool runsHere = true) : IAnalyticsService
{
    public List<string> Told { get; } = [];

    public List<AnalyticsRecord> Records { get; } = [];

    public List<(AnalyticsSession Session, TimeSpan Length, DateTimeOffset Ended)> Ends { get; } = [];

    public bool Throws { get; set; }

    public string Name { get; } = name;

    public bool RunsHere { get; } = runsHere;

    public void SessionStarted(AnalyticsSession session)
    {
        Check();
        Told.Add($"started {session.Number}");
    }

    public void SessionEnded(AnalyticsSession session, TimeSpan length, DateTimeOffset ended)
    {
        Check();
        Told.Add($"ended {session.Number} after {length.TotalSeconds:0}s");
        Ends.Add((session, length, ended));
    }

    public void Record(AnalyticsRecord sent)
    {
        Check();
        Told.Add($"{sent.Name} in {sent.Session.Number}");
        Records.Add(sent);
    }

    public void Flush()
    {
        Check();
        Told.Add("flush");
    }

    public void Forget()
    {
        Check();
        Told.Add("forget");
    }

    private void Check()
    {
        if (Throws)
        {
            throw new InvalidOperationException("the fake fails");
        }
    }
}

/// <summary>The time, as a test sets it.</summary>
internal sealed class Clock
{
    public DateTimeOffset Now { get; set; } = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    public void Pass(double seconds) => Now += TimeSpan.FromSeconds(seconds);
}

/// <summary>The player's data, as a file kept in memory.</summary>
internal sealed class Kept
{
    public string? Text { get; set; }

    public bool Refuses { get; set; }

    public AnalyticsState State() => new(
        () => Refuses ? throw new IOException("refused") : Text,
        text =>
        {
            if (Refuses)
            {
                throw new IOException("refused");
            }

            Text = text;
        });
}

[AnalyticsEvent]
internal readonly partial record struct BossDefeated(string Boss, float Seconds, bool Flawless);

[AnalyticsEvent]
internal readonly partial record struct Scored(string Mode, double Value);

/// <summary>A request the collector was sent: its path, its body and its signature.</summary>
internal sealed record CollectorRequest(string Path, string Body, string? Authorization);

/// <summary>
/// GameAnalytics' collector as a test answers it, with no network: each request kept, its clock
/// asked for answered with <see cref="ServerTime"/>, and each batch as <see cref="Answer"/> says.
/// </summary>
internal sealed class FakeCollector : HttpMessageHandler
{
    private readonly List<CollectorRequest> _requests = [];

    /// <summary>The server's clock, in seconds since 1970.</summary>
    public long ServerTime { get; set; }

    /// <summary>Whether it takes the game's events, as its answer to the clock says.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>What it answers asked for its clock.</summary>
    public HttpStatusCode InitStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Whether there is no network: every request fails.</summary>
    public bool Offline { get; set; }

    /// <summary>What it answers a batch of so many events, and the body it answers with.</summary>
    public Func<int, (HttpStatusCode Status, string Body)> Answer { get; set; } = _ => (HttpStatusCode.OK, string.Empty);

    /// <summary>What a batch waits for before it is answered; null for nothing.</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>Set once a batch has come, before it is answered.</summary>
    public TaskCompletionSource BatchCame { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public List<CollectorRequest> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    /// <summary>The events of each batch it was sent, in order.</summary>
    public List<JsonElement[]> Batches => [.. Requests.Where(request => request.Path.EndsWith("/events", StringComparison.Ordinal)).Select(request => JsonDocument.Parse(request.Body).RootElement.EnumerateArray().ToArray())];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = await request.Content!.ReadAsStringAsync(cancellationToken);
        string? signature = request.Headers.TryGetValues("Authorization", out IEnumerable<string>? values) ? values.Single() : null;
        lock (_requests)
        {
            _requests.Add(new CollectorRequest(request.RequestUri!.AbsolutePath, body, signature));
        }

        if (Offline)
        {
            throw new HttpRequestException("no network");
        }

        if (request.RequestUri.AbsolutePath.EndsWith("/init", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(InitStatus)
            {
                Content = new StringContent($"{{\"enabled\":{(Enabled ? "true" : "false")},\"server_ts\":{ServerTime},\"flags\":[]}}"),
            };
        }

        BatchCame.TrySetResult();
        if (Hold is { } hold)
        {
            await hold.Task;
        }

        (HttpStatusCode status, string answer) = Answer(JsonDocument.Parse(body).RootElement.GetArrayLength());
        return new HttpResponseMessage(status) { Content = new StringContent(answer) };
    }
}

/// <summary>The player's files, kept in memory, which the service's own thread writes.</summary>
internal sealed class KeptFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    public bool Refuses { get; set; }

    public string? this[string name]
    {
        get
        {
            lock (_files)
            {
                return _files.GetValueOrDefault(name);
            }
        }

        set
        {
            lock (_files)
            {
                if (value is null)
                {
                    _files.Remove(name);
                }
                else
                {
                    _files[name] = value;
                }
            }
        }
    }

    public GameAnalyticsFiles Files() => new(
        name => Refuses ? throw new IOException("refused") : this[name],
        (name, text) =>
        {
            if (Refuses)
            {
                throw new IOException("refused");
            }

            this[name] = text;
        });
}
