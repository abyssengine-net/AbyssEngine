using System.Text;
using Abyss.Core;

namespace Abyss.Analytics;

/// <summary>The player's answer to whether the game may send analytics about how they play.</summary>
public enum AnalyticsConsent
{
    /// <summary>Not asked yet. With Wait for Consent on, events wait in memory until the player answers.</summary>
    Unknown,

    /// <summary>Yes: events are sent.</summary>
    Granted,

    /// <summary>No: nothing is sent, and what was kept of the player is forgotten.</summary>
    Denied,
}

/// <summary>
/// The game's analytics: the events it sends to the analytics services its packages add, such as
/// GameAnalytics, and the player's consent. <c>world.Services.Get&lt;Analytics&gt;()</c>.
/// </summary>
/// <remarks>
/// <para>
/// An event is a type marked <see cref="AnalyticsEventAttribute"/>, sent with <see cref="Send{T}"/>,
/// which never waits and never throws; the services send it on their own threads, and keep what they
/// could not send until the game runs again.
/// </para>
/// <para>
/// A session is sent from the game's start to its end, or to its going to the background for 20
/// seconds on a phone: coming back later starts another. One the system ended without a word, or a
/// crash, is ended as the game starts again, as it was last seen playing.
/// </para>
/// <para>
/// With Project Settings > Analytics > Wait for Consent on, as it is by default, nothing leaves the
/// device until the game sets <see cref="Consent"/> from the player's answer: the events wait in
/// memory, and are sent once the player says yes, or dropped if they say no. Their answer is kept on
/// the device, so the game asks only once.
/// </para>
/// <para>
/// In Play in the editor, each event is shown in the Console with its fields and sent nowhere,
/// unless Project Settings says to send from the editor too. <see cref="Send{T}"/> may be called from
/// any thread.
/// </para>
/// </remarks>
public sealed class Analytics
{
    /// <summary>How long the game may be in the background before its session ends.</summary>
    internal static readonly TimeSpan SessionGap = TimeSpan.FromSeconds(20);

    /// <summary>How many events wait for the player's answer, the oldest let go of past it.</summary>
    internal const int MostHeld = 1000;

    /// <summary>How often the session going is kept as seen playing, so one ended without a word is ended near when it was.</summary>
    internal static readonly TimeSpan SeenEvery = TimeSpan.FromSeconds(30);

    private const string Source = "analytics";

    private readonly object _lock = new();
    private readonly AnalyticsState _state;
    private readonly bool _waitForConsent;
    private readonly bool _sendInEditor;
    private readonly Func<DateTimeOffset> _now;
    private readonly Action<string> _say;
    private readonly List<IAnalyticsService> _services = [];
    private readonly List<IAnalyticsService> _sending = [];
    private readonly List<Held> _held = [];
    private bool _started;
    private bool _stopped;
    private bool _inEditor;
    private bool _saidHeldFull;
    private Going? _going;
    private DateTimeOffset _seenAt;

    /// <param name="settings">Project Settings > Analytics.</param>
    /// <param name="state">What it keeps on this device.</param>
    /// <param name="now">The clock; the system's where none is given.</param>
    /// <param name="say">Where an event is shown in the editor; the log where none is given.</param>
    internal Analytics(AnalyticsSettings settings, AnalyticsState state, Func<DateTimeOffset>? now = null, Action<string>? say = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _state = state;
        _waitForConsent = settings.WaitForConsent;
        _sendInEditor = settings.SendInEditor;
        _now = now ?? (() => DateTimeOffset.UtcNow);
        _say = say ?? (text => Log.Write(LogSeverity.Info, Source, text));
    }

    /// <summary>
    /// The player's answer to whether the game may send analytics: set it from the game's own question,
    /// once they answer. Kept on the device, so it is the player's answer from then on, as the game
    /// starts again too. <see cref="AnalyticsConsent.Denied"/> forgets what was kept of them.
    /// </summary>
    public AnalyticsConsent Consent
    {
        get
        {
            lock (_lock)
            {
                return _state.Consent;
            }
        }

        set
        {
            lock (_lock)
            {
                if (value == _state.Consent)
                {
                    return;
                }

                _state.Answered(value);
                if (value == AnalyticsConsent.Denied)
                {
                    Refused();
                }
                else
                {
                    Flow();
                }
            }
        }
    }

    /// <summary>The names of the services the game's events go to from where it runs, as they were when the game started: <c>GameAnalytics</c>.</summary>
    public IReadOnlyList<string> Services
    {
        get
        {
            lock (_lock)
            {
                return [.. _sending.Select(service => service.Name)];
            }
        }
    }

    /// <summary>
    /// Sends <paramref name="sent"/>, an event of a type marked <see cref="AnalyticsEventAttribute"/>, to
    /// every service, in the session going: now, or once the player's consent allows. Never waits, and
    /// never throws.
    /// </summary>
    /// <typeparam name="T">The event's type.</typeparam>
    /// <param name="sent">The event.</param>
    public void Send<T>(T sent)
        where T : IAnalyticsEvent
    {
        ArgumentNullException.ThrowIfNull(sent);
        var fields = new AnalyticsFields();
        sent.WriteFields(fields);
        lock (_lock)
        {
            if (_stopped)
            {
                return;
            }

            var held = new Held(sent.EventName, fields, _now(), sent);
            if (!_started)
            {
                Hold(held);
                return;
            }

            Settle(held);
        }
    }

    /// <summary>
    /// Adds a service the game's events are sent to: what a service's package does as its plugin
    /// builds, after Analytics' own, before the game starts.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <exception cref="InvalidOperationException">The game has started, or a service of that name is added.</exception>
    public void AddService(IAnalyticsService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        lock (_lock)
        {
            if (_started)
            {
                throw new InvalidOperationException($"{service.Name} is added after the game started: add a service as its plugin builds.");
            }

            if (_services.Any(added => string.Equals(added.Name, service.Name, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"A service named {service.Name} is added already.");
            }

            _services.Add(service);
        }
    }

    /// <summary>Starts: the services that run here picked, the session begun, and what was sent before sent on. The plugin's, as the game starts.</summary>
    /// <param name="inEditor">Whether the game plays in the editor.</param>
    internal void Start(bool inEditor)
    {
        lock (_lock)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            _inEditor = inEditor;
            foreach (IAnalyticsService service in _services)
            {
                if (Ask(service, () => service.RunsHere, false))
                {
                    _sending.Add(service);
                }
            }

            _going = new Going(Guid.NewGuid(), _now());
            Held[] early = [.. _held];
            _held.Clear();
            Flow();
            foreach (Held held in early)
            {
                Settle(held);
            }
        }
    }

    /// <summary>Says the game went to the background or came back: the session kept as seen, and what the services keep sent, going; and coming back late, another session. The plugin's.</summary>
    internal void Background(bool inBackground)
    {
        lock (_lock)
        {
            if (!_started || _stopped || _going is not { } going)
            {
                return;
            }

            DateTimeOffset now = _now();
            if (inBackground)
            {
                going.BackgroundSince ??= now;
                if (going.Told is not null)
                {
                    _state.Seen(now);
                    _seenAt = now;
                    Each(service => service.Flush());
                }

                return;
            }

            if (going.BackgroundSince is not { } since)
            {
                return;
            }

            going.BackgroundSince = null;
            if (now - since < SessionGap)
            {
                going.Away += now - since;
                return;
            }

            End(going, since);
            _going = new Going(Guid.NewGuid(), now);
            Flow();
        }
    }

    /// <summary>Keeps the session going as seen playing, now and then: the plugin's, each frame.</summary>
    internal void Tick()
    {
        lock (_lock)
        {
            if (_going?.Told is null || _going.BackgroundSince is not null || _stopped)
            {
                return;
            }

            DateTimeOffset now = _now();
            if (now - _seenAt >= SeenEvery)
            {
                _state.Seen(now);
                _seenAt = now;
            }
        }
    }

    /// <summary>Stops: the session ended, and what the services keep sent. The plugin's, as the game stops.</summary>
    internal void Stop()
    {
        lock (_lock)
        {
            if (!_started || _stopped)
            {
                return;
            }

            _stopped = true;
            _held.Clear();
            if (_going is { } going)
            {
                End(going, going.BackgroundSince ?? _now());
                if (going.Told is not null)
                {
                    Each(service => service.Flush());
                }
            }
        }
    }

    /// <summary>Whether the game's events go anywhere: started and not stopped, outside the editor or sending from it, with a service that runs here.</summary>
    private bool Sends => _started && !_stopped && (!_inEditor || _sendInEditor) && _sending.Count > 0;

    /// <summary>Whether the player's answer lets the game send: yes, or not asked where they need not be.</summary>
    private bool Allows => _state.Consent == AnalyticsConsent.Granted || (_state.Consent == AnalyticsConsent.Unknown && !_waitForConsent);

    /// <summary>Begins sending, where the player's answer now allows it: the session told, and what waited for it sent.</summary>
    private void Flow()
    {
        if (!Sends || !Allows || _going is not { } going)
        {
            return;
        }

        if (going.Told is null)
        {
            Guid player = _state.PlayerId();

            // The session the game left going as it was stopped without a word - the system ended it
            // in the background, or it crashed - ended as it was last seen playing.
            if (_state.Open is { } left && left.Id != going.Id)
            {
                var session = new AnalyticsSession(left.Id, left.Number, left.Started, player);
                TimeSpan length = left.Last > left.Started ? left.Last - left.Started : TimeSpan.Zero;
                Each(service => service.SessionEnded(session, length, left.Last));
                _state.Ended();
            }

            DateTimeOffset now = _now();
            int number = _state.Started(going.Id, going.Started, now);
            going.Told = new AnalyticsSession(going.Id, number, going.Started, player);
            _seenAt = now;
            AnalyticsSession told = going.Told;
            Each(service => service.SessionStarted(told));
        }

        foreach (Held held in _held)
        {
            Record(held, going.Told);
        }

        _held.Clear();
    }

    /// <summary>The player said no: nothing waits, and the services and the device forget them.</summary>
    private void Refused()
    {
        _held.Clear();
        if (Sends)
        {
            Each(service => service.Forget());
        }

        _state.Forget();
        if (_going is { } going)
        {
            going.Told = null;
        }
    }

    /// <summary>Sends an event the game sent, keeps it for the player's answer, or drops it; and in the editor, says which.</summary>
    private void Settle(Held held)
    {
        AnalyticsConsent consent = _state.Consent;
        bool waits = !Allows && consent != AnalyticsConsent.Denied;
        if (_inEditor)
        {
            _say(Shown(held, consent == AnalyticsConsent.Denied ? " (not sent: the player said no)" : waits ? " (waiting for the player's consent)" : string.Empty));
        }

        if (!Sends)
        {
            return;
        }

        if (Allows && _going?.Told is { } session)
        {
            Record(held, session);
        }
        else if (waits)
        {
            Hold(held);
        }
    }

    private void Record(Held held, AnalyticsSession session)
    {
        var record = new AnalyticsRecord(held.Name, held.Fields, held.Sent, session, held.Event);
        Each(service => service.Record(record));
    }

    private void Hold(Held held)
    {
        if (_held.Count >= MostHeld)
        {
            _held.RemoveAt(0);
            if (!_saidHeldFull)
            {
                _saidHeldFull = true;
                Log.Write(LogSeverity.Warning, Source, $"more than {MostHeld} events wait for the player's consent; the oldest are let go of. Set Analytics.Consent once the player answers.");
            }
        }

        _held.Add(held);
    }

    /// <summary>Ends <paramref name="going"/> at <paramref name="ended"/>, where the services were told it started.</summary>
    private void End(Going going, DateTimeOffset ended)
    {
        if (going.Told is not { } session)
        {
            return;
        }

        TimeSpan length = ended - session.Started - going.Away;
        if (length < TimeSpan.Zero)
        {
            length = TimeSpan.Zero;
        }

        Each(service => service.SessionEnded(session, length, ended));
        _state.Ended();
    }

    /// <summary>Tells each service that sends, one failing not keeping the rest from being told.</summary>
    private void Each(Action<IAnalyticsService> tell)
    {
        foreach (IAnalyticsService service in _sending)
        {
            Ask(service, () =>
            {
                tell(service);
                return true;
            }, false);
        }
    }

    /// <summary>What <paramref name="asked"/> of <paramref name="service"/> answers, or <paramref name="failed"/> where it throws, which is said: a service's mistake never stops the game.</summary>
    private static T Ask<T>(IAnalyticsService service, Func<T> asked, T failed)
    {
        try
        {
            return asked();
        }
        catch (Exception thrown) when (thrown is not OutOfMemoryException)
        {
            Log.Write(LogSeverity.Error, Source, $"{service.Name} failed: {thrown}");
            return failed;
        }
    }

    /// <summary>An event as the Console shows it: <c>level_complete level=3 seconds=42.5</c>.</summary>
    private static string Shown(Held held, string fate)
    {
        var text = new StringBuilder(held.Name);
        foreach (AnalyticsField field in held.Fields)
        {
            text.Append(' ').Append(field);
        }

        return text.Append(fate).ToString();
    }

    /// <summary>An event as the game sent it, until it is sent or dropped.</summary>
    private sealed record Held(string Name, IReadOnlyList<AnalyticsField> Fields, DateTimeOffset Sent, IAnalyticsEvent Event);

    /// <summary>The session going: its id, when it started, how long it was in the background and since when it is, and the session the services were told of; null before they were.</summary>
    private sealed class Going(Guid id, DateTimeOffset started)
    {
        public Guid Id { get; } = id;

        public DateTimeOffset Started { get; } = started;

        public TimeSpan Away { get; set; }

        public DateTimeOffset? BackgroundSince { get; set; }

        public AnalyticsSession? Told { get; set; }
    }
}
