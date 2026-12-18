using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// GameAnalytics as a service of Analytics: the game's events kept in the player's data and sent to
/// GameAnalytics' collector in batches, signed with the secret key of the platform the game runs on.
/// </summary>
/// <remarks>
/// <para>
/// What it is told waits in memory and in its file (<see cref="GameAnalyticsFiles"/>), and is sent on
/// a thread of its own every 20 seconds, at once as the game goes to the background or stops, and
/// what was left as the game last ran as it starts. A batch GameAnalytics took, or refused as it
/// says to drop (400 and 401), is crossed off; one it could not be sent - no network, a server's
/// error - is sent again later, waiting longer after each failure, up to 5 minutes.
/// </para>
/// <para>
/// GameAnalytics is asked first, once each time the game runs, for its clock, which each event's
/// time is moved to, and whether it takes the game's events: keys it refuses, or a game it turned off,
/// send nothing more until the game runs again, which is said once in the log.
/// </para>
/// <para>
/// It sends only once Analytics tells it something as the game runs: never from the editor, or before
/// the player's consent, unless Analytics says so.
/// </para>
/// </remarks>
internal sealed class GameAnalyticsService : IAnalyticsService
{
    /// <summary>The most events a batch holds, as GameAnalytics' own SDKs send.</summary>
    internal const int MostInBatch = 500;

    /// <summary>The most bytes a batch holds: under the collector's limit of 1 MB.</summary>
    internal const int MostBatchBytes = 900_000;

    /// <summary>The most events that wait, the oldest let go of past it: about a megabyte of the player's data.</summary>
    internal const int MostKept = 2000;

    /// <summary>How often what waits is sent.</summary>
    internal static readonly TimeSpan SendEvery = TimeSpan.FromSeconds(20);

    /// <summary>How long what changed waits to be written to the player's data, so a burst of events is written once.</summary>
    internal static readonly TimeSpan KeepAfter = TimeSpan.FromSeconds(2);

    /// <summary>The longest wait before sending again after failures.</summary>
    internal static readonly TimeSpan MostWait = TimeSpan.FromMinutes(5);

    /// <summary>GameAnalytics' collector.</summary>
    internal static readonly Uri Collector = new("https://api.gameanalytics.com/");

    private const string Source = "gameanalytics";

    private readonly object _lock = new();
    private readonly object _keeping = new();
    private readonly ManualResetEventSlim _idle = new(initialState: true);
    private readonly GameAnalyticsKeys? _keys;
    private readonly GameAnalyticsPlatform _platform;
    private readonly Lazy<GameAnalyticsDevice> _device;
    private readonly string _build;
    private readonly GameAnalyticsFiles _files;
    private readonly HttpClient _client;
    private readonly Func<DateTimeOffset> _now;
    private readonly bool _managedSigning;
    private readonly Uri _collector;

    private readonly List<GameAnalyticsEvent> _waiting = [];
    private readonly Dictionary<string, int> _tries = new(StringComparer.Ordinal);
    private List<GameAnalyticsEvent>? _sending;
    private long _transactions;
    private bool _told;
    private bool _loaded;
    private bool _queueChanged;
    private bool _stateChanged;
    private DateTimeOffset _changedAt;
    private long _snapshots;
    private long _written;
    private Task? _work;
    private bool _flushing;
    private DateTimeOffset _nextSend = DateTimeOffset.MinValue;
    private TimeSpan _wait = SendEvery;
    private int _batchLimit = MostInBatch;
    private long? _offset;
    private bool _off;
    private int _forgotten;
    private bool _saidDropped;
    private bool _saidRefusedEvents;
    private bool _saidUnkept;

    /// <param name="keys">The keys of the platform the game runs on; null where Project Settings has none, and nothing is sent.</param>
    /// <param name="platform">The platform the game runs on.</param>
    /// <param name="device">The device, asked once the first event is.</param>
    /// <param name="version">The game's version.</param>
    /// <param name="files">Where it keeps what waits.</param>
    /// <param name="handler">What sends its requests; .NET's own where none is given.</param>
    /// <param name="now">The clock; the system's where none is given.</param>
    /// <param name="managedSigning">Whether to sign with the SHA-256 of the package, as in a browser.</param>
    /// <param name="collector">The collector; GameAnalytics' own where none is given.</param>
    internal GameAnalyticsService(
        GameAnalyticsKeys? keys,
        GameAnalyticsPlatform platform,
        Func<GameAnalyticsDevice> device,
        string version,
        GameAnalyticsFiles files,
        HttpMessageHandler? handler = null,
        Func<DateTimeOffset>? now = null,
        bool managedSigning = false,
        Uri? collector = null)
    {
        _keys = keys;
        _platform = platform;
        _device = new Lazy<GameAnalyticsDevice>(device, LazyThreadSafetyMode.ExecutionAndPublication);
        _build = GameAnalyticsEvents.Build(version);
        _files = files;
        _client = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _client.Timeout = TimeSpan.FromSeconds(30);
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _managedSigning = managedSigning;
        _collector = collector ?? Collector;
    }

    /// <inheritdoc/>
    public string Name => "GameAnalytics";

    /// <inheritdoc/>
    public bool RunsHere => _keys is not null;

    /// <summary>The work going on its thread, or null: for its tests to wait for.</summary>
    internal Task? Running
    {
        get
        {
            lock (_lock)
            {
                return _work;
            }
        }
    }

    /// <inheritdoc/>
    public void SessionStarted(AnalyticsSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        GameAnalyticsDevice device = _device.Value;
        lock (_lock)
        {
            Add(GameAnalyticsEvents.User(session, device, _build));
        }
    }

    /// <inheritdoc/>
    public void SessionEnded(AnalyticsSession session, TimeSpan length, DateTimeOffset ended)
    {
        ArgumentNullException.ThrowIfNull(session);
        GameAnalyticsDevice device = _device.Value;
        lock (_lock)
        {
            Add(GameAnalyticsEvents.SessionEnd(session, length, ended, device, _build));
        }
    }

    /// <inheritdoc/>
    public void Record(AnalyticsRecord sent)
    {
        ArgumentNullException.ThrowIfNull(sent);
        GameAnalyticsDevice device = _device.Value;
        lock (_lock)
        {
            Load();
            Add(sent.Event switch
            {
                LevelStarted started => GameAnalyticsEvents.Progression(sent, "Start", GameAnalyticsEvents.Level(started.Level), null, null, device, _build),
                LevelCompleted completed => Ended(sent, "Complete", completed.Level, completed.Score, device),
                LevelFailed failed => Ended(sent, "Fail", failed.Level, failed.Score, device),
                CurrencyEarned earned => GameAnalyticsEvents.Resource(sent, true, earned.Currency, earned.Amount, earned.Category, earned.Item, device, _build),
                CurrencySpent spent => GameAnalyticsEvents.Resource(sent, false, spent.Currency, spent.Amount, spent.Category, spent.Item, device, _build),
                Purchased purchased => Bought(sent, purchased, device),
                _ => GameAnalyticsEvents.Design(sent, device, _build),
            });
        }
    }

    /// <inheritdoc/>
    public void Flush()
    {
        lock (_lock)
        {
            if (_told)
            {
                _flushing = true;
                Pump();
            }
        }
    }

    /// <inheritdoc/>
    public void Forget()
    {
        lock (_lock)
        {
            Load();
            _forgotten++;
            _waiting.Clear();
            _sending = null;
            _transactions = 0;
            _tries.Clear();
            _flushing = false;
            Changed(queue: true, state: true);
            Pump();
        }
    }

    /// <summary>
    /// Writes what changed a while ago to the player's data, and sends what waits once it is time: on
    /// its own thread, started here. The plugin's, each frame.
    /// </summary>
    internal void Step()
    {
        lock (_lock)
        {
            if (_work is not null || !_told)
            {
                return;
            }

            DateTimeOffset now = _now();
            if (SendDue(now) || ((_queueChanged || _stateChanged) && now - _changedAt >= KeepAfter))
            {
                Pump();
            }
        }
    }

    /// <summary>
    /// Keeps what waits in the player's data at once, as the game stops, then sends it and waits up to
    /// <paramref name="wait"/> for the sending to end, so a batch GameAnalytics took is crossed off
    /// before the game ends: what is not sent by then is sent as the game next runs. The plugin's, as
    /// the game stops.
    /// </summary>
    /// <remarks>
    /// Kept here, on the engine thread, rather than by the service's thread, which may be waiting on a
    /// batch sent before: a game whose process ends as it stops still keeps the session's end.
    /// </remarks>
    internal void Stop(TimeSpan wait)
    {
        Keep();
        lock (_lock)
        {
            if (_told)
            {
                _flushing = true;
                Pump();
            }
        }

        // Its own thread's work, which never resumes on the engine thread, so is never held up by this wait.
        if (wait > TimeSpan.Zero)
        {
            _idle.Wait(wait);
        }

        Task? work = Running;
        if (work is null)
        {
            _client.Dispose();
        }
        else
        {
            work.ContinueWith(_ => _client.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    /// <summary>A level ended: its tries counted, and the count cleared once it is completed, as GameAnalytics counts attempts.</summary>
    private GameAnalyticsEvent Ended(AnalyticsRecord sent, string status, string? level, int? score, GameAnalyticsDevice device)
    {
        string progression = GameAnalyticsEvents.Level(level);
        int attempt = _tries.TryGetValue(progression, out int tried) ? tried + 1 : 1;
        if (status == "Complete")
        {
            _tries.Remove(progression);
        }
        else
        {
            _tries[progression] = attempt;
        }

        Changed(queue: false, state: true);
        return GameAnalyticsEvents.Progression(sent, status, progression, score, attempt, device, _build);
    }

    /// <summary>A purchase: counted among the player's, as GameAnalytics numbers them.</summary>
    private GameAnalyticsEvent Bought(AnalyticsRecord sent, Purchased purchased, GameAnalyticsDevice device)
    {
        _transactions++;
        Changed(queue: false, state: true);
        return GameAnalyticsEvents.Business(sent, purchased, _transactions, device, _build);
    }

    /// <summary>Keeps <paramref name="added"/> to send, the oldest let go of past <see cref="MostKept"/>.</summary>
    private void Add(GameAnalyticsEvent added)
    {
        Load();
        _told = true;
        _waiting.Add(added);
        int over = _waiting.Count + (_sending?.Count ?? 0) - MostKept;
        if (over > 0)
        {
            _waiting.RemoveRange(0, Math.Min(over, _waiting.Count));
            if (!_saidDropped)
            {
                _saidDropped = true;
                Log.Write(LogSeverity.Warning, Source, $"more than {MostKept} events wait to be sent to GameAnalytics; the oldest are let go of.");
            }
        }

        Changed(queue: true, state: false);
    }

    private void Changed(bool queue, bool state)
    {
        if (!_queueChanged && !_stateChanged)
        {
            _changedAt = _now();
        }

        _queueChanged |= queue;
        _stateChanged |= state;
    }

    /// <summary>Reads what the game left to send as it last ran, and the player's counts, once, as the service is first told something.</summary>
    private void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        try
        {
            if (_files.Read(GameAnalyticsFiles.QueueName) is { } queue)
            {
                foreach (string line in queue.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (GameAnalyticsEvent.Read(line) is { } kept)
                    {
                        _waiting.Add(kept);
                    }
                }
            }

            if (_files.Read(GameAnalyticsFiles.StateName) is { } state)
            {
                ReadState(state);
            }
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            Unkept($"could not be read: {failed.Message}");
        }
    }

    private void ReadState(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            if (root.TryGetProperty("transactions", out JsonElement transactions) && transactions.TryGetInt64(out long count) && count > 0)
            {
                _transactions = count;
            }

            if (root.TryGetProperty("tries", out JsonElement tries) && tries.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty level in tries.EnumerateObject())
                {
                    if (level.Value.TryGetInt32(out int tried) && tried > 0)
                    {
                        _tries[level.Name] = tried;
                    }
                }
            }
        }
        catch (JsonException)
        {
            // A file no longer whole starts the counts again, as a new player's.
        }
    }

    private string? WrittenState()
    {
        if (_transactions == 0 && _tries.Count == 0)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("transactions", _transactions);
            writer.WriteStartObject("tries");
            foreach ((string level, int tried) in _tries)
            {
                writer.WriteNumber(level, tried);
            }

            writer.WriteEndObject();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Whether a batch is to be sent now: told something, with keys GameAnalytics takes, nothing in flight, and something waiting at its time or as the game leaves.</summary>
    private bool SendDue(DateTimeOffset now) =>
        _told && !_off && _keys is not null && _sending is null && _waiting.Count > 0 && (_flushing || now >= _nextSend);

    /// <summary>Starts the work on its thread, where none is going.</summary>
    private void Pump()
    {
        if (_work is null)
        {
            _idle.Reset();
            _work = Task.Run(Run);
        }
    }

    /// <summary>Does the work, its mistake said and the work ended, so the next frame starts it again rather than nothing ever sending.</summary>
    private async Task Run()
    {
        try
        {
            await Loop().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            lock (_lock)
            {
                _work = null;
                _idle.Set();
                Later(_now());
            }

            Log.Write(LogSeverity.Error, Source, $"GameAnalytics failed: {failed}");
        }
    }

    /// <summary>Writes what changed, and sends batch after batch while one is due, until nothing is left to do.</summary>
    private async Task Loop()
    {
        while (true)
        {
            bool send;
            lock (_lock)
            {
                send = SendDue(_now());
                if (!send && !_queueChanged && !_stateChanged)
                {
                    _work = null;
                    _idle.Set();
                    return;
                }
            }

            Keep();
            if (send)
            {
                await SendBatch().ConfigureAwait(false);
            }
        }
    }

    /// <summary>What waits, in flight first, a line each as the file keeps it; null for nothing.</summary>
    private string? Lines()
    {
        IEnumerable<GameAnalyticsEvent> kept = (_sending ?? []).Concat(_waiting);
        string lines = string.Join('\n', kept.Select(each => each.Line));
        return lines.Length == 0 ? null : lines + "\n";
    }

    /// <summary>
    /// Writes what waits and the counts to the player's data, where they changed: by the service's thread,
    /// or the engine's as the game stops. Both files each time, from what they were as the lock was
    /// held, numbered, so one taken earlier and written later never undoes a newer one.
    /// </summary>
    private void Keep()
    {
        string? queue;
        string? state;
        long snapshot;
        lock (_lock)
        {
            if (!_queueChanged && !_stateChanged)
            {
                return;
            }

            queue = Lines();
            state = WrittenState();
            _queueChanged = false;
            _stateChanged = false;
            snapshot = ++_snapshots;
        }

        lock (_keeping)
        {
            if (snapshot < _written)
            {
                return;
            }

            try
            {
                _files.Write(GameAnalyticsFiles.QueueName, queue);
                _files.Write(GameAnalyticsFiles.StateName, state);
                _written = snapshot;
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                lock (_lock)
                {
                    Unkept($"could not be written: {failed.Message}");
                }
            }
        }
    }

    private void Unkept(string why)
    {
        if (!_saidUnkept)
        {
            _saidUnkept = true;
            Log.Write(LogSeverity.Warning, Source, $"what waits to be sent to GameAnalytics {why}; it is kept for this run only");
        }
    }

    /// <summary>Sends the oldest batch that waits, asking GameAnalytics for its clock first where it was not asked yet.</summary>
    private async Task SendBatch()
    {
        bool asked;
        lock (_lock)
        {
            asked = _offset is not null;
        }

        if (!asked && !await Init().ConfigureAwait(false))
        {
            return;
        }

        GameAnalyticsKeys keys = _keys!;
        int forgotten;
        List<GameAnalyticsEvent> batch;
        byte[] body;
        lock (_lock)
        {
            if (!SendDue(_now()) || _offset is not { } offset)
            {
                return;
            }

            forgotten = _forgotten;
            batch = [];
            var text = new StringBuilder("[");
            int bytes = 2;
            foreach (GameAnalyticsEvent waiting in _waiting)
            {
                string sent = waiting.Sent(offset);
                int size = Encoding.UTF8.GetByteCount(sent) + 1;
                if (batch.Count == _batchLimit || (batch.Count > 0 && bytes + size > MostBatchBytes))
                {
                    break;
                }

                text.Append(batch.Count == 0 ? string.Empty : ",").Append(sent);
                bytes += size;
                batch.Add(waiting);
            }

            _waiting.RemoveRange(0, batch.Count);
            _sending = batch;
            body = Encoding.UTF8.GetBytes(text.Append(']').ToString());
        }

        HttpStatusCode? status = null;
        string answer = string.Empty;
        try
        {
            using HttpRequestMessage request = Signed($"v2/{keys.GameKey}/events", body, keys);
            using HttpResponseMessage response = await _client.SendAsync(request).ConfigureAwait(false);
            status = response.StatusCode;
            answer = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is HttpRequestException or TaskCanceledException or IOException or PlatformNotSupportedException)
        {
            // No network, or no answer in time: sent again later, or crossed off where the answer came.
        }

        lock (_lock)
        {
            if (forgotten != _forgotten)
            {
                // Forgotten while it was sent: nothing of it is kept.
                return;
            }

            DateTimeOffset now = _now();
            switch (status)
            {
                case HttpStatusCode.OK:
                    // GameAnalytics took the events it could, and lists any it refused, with why.
                    Sent(now);
                    SayRefused(answer, batch.Count, all: false);
                    break;
                case HttpStatusCode.BadRequest:
                    // It refused every event of the batch, or the batch itself.
                    Sent(now);
                    SayRefused(answer, batch.Count, all: true);
                    break;
                case HttpStatusCode.Unauthorized:
                    Sent(now);
                    Refused();
                    break;
                case HttpStatusCode.RequestEntityTooLarge when batch.Count > 1:
                    _batchLimit = Math.Max(1, batch.Count / 2);
                    _waiting.InsertRange(0, batch);
                    _sending = null;
                    break;
                case HttpStatusCode.RequestEntityTooLarge:
                    Sent(now);
                    Log.Write(LogSeverity.Warning, Source, "GameAnalytics refused an event as too large; it is let go of.");
                    break;
                default:
                    Failed(now);
                    break;
            }
        }
    }

    /// <summary>The batch in flight crossed off, and the next sent at once while more wait, or in <see cref="SendEvery"/>.</summary>
    private void Sent(DateTimeOffset now)
    {
        _sending = null;
        _wait = SendEvery;
        Changed(queue: true, state: false);
        if (_waiting.Count == 0)
        {
            _flushing = false;
            _nextSend = now + SendEvery;
        }
    }

    /// <summary>The batch in flight put back first, and sent again after a wait twice the last, up to <see cref="MostWait"/>.</summary>
    private void Failed(DateTimeOffset now)
    {
        if (_sending is { } batch)
        {
            _waiting.InsertRange(0, batch);
            _sending = null;
        }

        Later(now);
    }

    private void Later(DateTimeOffset now)
    {
        _flushing = false;
        _nextSend = now + _wait;
        _wait = _wait * 2 > MostWait ? MostWait : _wait * 2;
    }

    /// <summary>GameAnalytics refused the keys: nothing more is sent as the game runs, which is said once.</summary>
    private void Refused()
    {
        if (!_off)
        {
            _off = true;
            Log.Write(LogSeverity.Error, Source, $"GameAnalytics refused the game key and secret key of {_platform} in Project Settings > Analytics > GameAnalytics; nothing more is sent as the game runs.");
        }
    }

    /// <summary>Asks GameAnalytics for its clock, and whether it takes the game's events: whether it can be sent to.</summary>
    private async Task<bool> Init()
    {
        GameAnalyticsKeys keys = _keys!;
        GameAnalyticsDevice device = _device.Value;
        byte[] body;
        using (var buffer = new MemoryStream())
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                writer.WriteString("platform", device.Platform);
                writer.WriteString("os_version", device.OsVersion);
                writer.WriteString("sdk_version", GameAnalyticsEvents.SdkVersion);
                if (_build.Length > 0)
                {
                    writer.WriteString("build", _build);
                }

                writer.WriteEndObject();
            }

            body = buffer.ToArray();
        }

        HttpStatusCode? status = null;
        string answer = string.Empty;
        try
        {
            using HttpRequestMessage request = Signed($"v2/{keys.GameKey}/init", body, keys);
            using HttpResponseMessage response = await _client.SendAsync(request).ConfigureAwait(false);
            status = response.StatusCode;
            answer = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        }
        catch (Exception failed) when (failed is HttpRequestException or TaskCanceledException or IOException or PlatformNotSupportedException)
        {
            // No network: asked again later.
        }

        lock (_lock)
        {
            DateTimeOffset now = _now();
            if (status == HttpStatusCode.Unauthorized)
            {
                Refused();
                return false;
            }

            if (status != HttpStatusCode.OK || Clock(answer) is not { } clock)
            {
                Later(now);
                return false;
            }

            if (!clock.Enabled)
            {
                _off = true;
                Log.Write(LogSeverity.Warning, Source, "GameAnalytics takes no events of this game now: it is turned off there. Nothing is sent as the game runs.");
                return false;
            }

            _offset = clock.Server - now.ToUnixTimeSeconds();
            return true;
        }
    }

    /// <summary>Whether GameAnalytics takes the game's events, and its clock in seconds since 1970, from its answer to <see cref="Init"/>; null for an answer that is none.</summary>
    private static (bool Enabled, long Server)? Clock(string answer)
    {
        try
        {
            using var document = JsonDocument.Parse(answer);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("server_ts", out JsonElement server) || !server.TryGetInt64(out long time))
            {
                return null;
            }

            bool enabled = !root.TryGetProperty("enabled", out JsonElement on) || on.ValueKind != JsonValueKind.False;
            return (enabled, time);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A request of <paramref name="body"/> to the collector's <paramref name="path"/>, signed as GameAnalytics checks it.</summary>
    private HttpRequestMessage Signed(string path, byte[] body, GameAnalyticsKeys keys)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_collector, path))
        {
            Content = new ByteArrayContent(body),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TryAddWithoutValidation("Authorization", GameAnalyticsSigning.Sign(body, keys.SecretKey, _managedSigning));
        return request;
    }

    /// <summary>
    /// Says once which events GameAnalytics refused, and why, from its answer to a batch: a list of
    /// each refused event with its errors, or, where it refused <paramref name="all"/> of them, that.
    /// </summary>
    private void SayRefused(string answer, int sent, bool all)
    {
        if (_saidRefusedEvents)
        {
            return;
        }

        string? why = Refusals(answer);
        if (why is null && !all)
        {
            return;
        }

        _saidRefusedEvents = true;
        Log.Write(LogSeverity.Warning, Source, why is null
            ? $"GameAnalytics refused a batch of {sent} of the game's events, saying nothing of why."
            : $"GameAnalytics refused some of the game's events: {why}");
    }

    /// <summary>The events an answer lists as refused, each with its errors, <c>business Gems:Bad (no_match at /currency)</c>; null for none.</summary>
    private static string? Refusals(string answer)
    {
        const int MostSaid = 5;
        try
        {
            using var document = JsonDocument.Parse(answer);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            List<string> said = [];
            foreach (JsonElement refused in document.RootElement.EnumerateArray())
            {
                if (refused.ValueKind != JsonValueKind.Object
                    || !refused.TryGetProperty("errors", out JsonElement errors) || errors.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                string what = refused.TryGetProperty("event", out JsonElement sent) && sent.ValueKind == JsonValueKind.Object
                    ? $"{Text(sent, "category")} {Text(sent, "event_id")}".Trim()
                    : "an event";
                IEnumerable<string> why = errors.EnumerateArray()
                    .Where(error => error.ValueKind == JsonValueKind.Object)
                    .Select(error => $"{Text(error, "error_type")} at {Text(error, "path")}");
                said.Add($"{what} ({string.Join(", ", why)})");
            }

            return said.Count == 0 ? null
                : string.Join("; ", said.Take(MostSaid)) + (said.Count > MostSaid ? $"; and {said.Count - MostSaid} more" : string.Empty);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement found) && found.ValueKind == JsonValueKind.String ? found.GetString() ?? string.Empty : string.Empty;
}
