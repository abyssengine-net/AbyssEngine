using System.Globalization;
using System.Text.Json;
using Abyss.Core;

namespace Abyss.Analytics;

/// <summary>
/// What Analytics keeps on this device, in the player's data: the player's answer, their id, how many
/// sessions they had, and the session that is going, with when it was last seen playing - so one the
/// system ended without a word is ended as the game starts again.
/// </summary>
/// <remarks>
/// Read once, as it is first asked, and written whole as it changes. Where the player's data can't be
/// read or written - no folder for it, or the platform refuses - it is kept for this run only, and
/// that is said once.
/// </remarks>
internal sealed class AnalyticsState
{
    /// <summary>Its file, among the player's data.</summary>
    internal const string FileName = $"{Preferences.PackagesFolder}/abyss.analytics/state.json";

    private const string Source = "analytics";

    private readonly Func<string?> _read;
    private readonly Action<string> _write;
    private bool _loaded;
    private bool _saidUnkept;
    private AnalyticsConsent _consent;
    private Guid? _player;
    private int _sessions;
    private OpenSession? _open;

    /// <param name="read">Reads its file, null where there is none.</param>
    /// <param name="write">Writes its file whole.</param>
    internal AnalyticsState(Func<string?> read, Action<string> write)
    {
        _read = read;
        _write = write;
    }

    /// <summary>One kept in <paramref name="preferences"/>, the player's data.</summary>
    internal static AnalyticsState In(Preferences preferences) =>
        new(() => preferences.ReadText(FileName), text => preferences.WriteText(FileName, text));

    /// <summary>The player's answer, as the game last set it.</summary>
    public AnalyticsConsent Consent
    {
        get
        {
            Load();
            return _consent;
        }
    }

    /// <summary>The player's id; null before their consent was first given, and after they refused it.</summary>
    public Guid? Player
    {
        get
        {
            Load();
            return _player;
        }
    }

    /// <summary>How many sessions the player had on this device.</summary>
    public int Sessions
    {
        get
        {
            Load();
            return _sessions;
        }
    }

    /// <summary>The session going, or the one the game left going as it was stopped without a word; null for none.</summary>
    public OpenSession? Open
    {
        get
        {
            Load();
            return _open;
        }
    }

    /// <summary>Keeps the player's answer.</summary>
    public void Answered(AnalyticsConsent consent)
    {
        Load();
        _consent = consent;
        Save();
    }

    /// <summary>The player's id, made where they have none yet.</summary>
    public Guid PlayerId()
    {
        Load();
        if (_player is { } player)
        {
            return player;
        }

        _player = Guid.NewGuid();
        Save();
        return _player.Value;
    }

    /// <summary>Counts a session started, and keeps it as the one going, seen playing at <paramref name="seen"/>: its number.</summary>
    public int Started(Guid id, DateTimeOffset started, DateTimeOffset seen)
    {
        Load();
        _sessions++;
        _open = new OpenSession(id, _sessions, started, seen);
        Save();
        return _sessions;
    }

    /// <summary>Keeps <paramref name="seen"/> as when the session going was last seen playing.</summary>
    public void Seen(DateTimeOffset seen)
    {
        Load();
        if (_open is { } open)
        {
            _open = open with { Last = seen };
            Save();
        }
    }

    /// <summary>Forgets the session going, as it has ended.</summary>
    public void Ended()
    {
        Load();
        if (_open is not null)
        {
            _open = null;
            Save();
        }
    }

    /// <summary>Forgets the player: their id, their sessions and the one going; their answer is kept.</summary>
    public void Forget()
    {
        Load();
        _player = null;
        _sessions = 0;
        _open = null;
        Save();
    }

    private void Load()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        string? text;
        try
        {
            text = _read();
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Unkept($"could not be read: {failed.Message}");
            return;
        }

        if (text is null)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("it is not an object");
            }

            _consent = Text(root, "consent") switch
            {
                "granted" => AnalyticsConsent.Granted,
                "denied" => AnalyticsConsent.Denied,
                _ => AnalyticsConsent.Unknown,
            };
            _player = Guid.TryParse(Text(root, "player"), out Guid player) ? player : null;
            _sessions = root.TryGetProperty("sessions", out JsonElement sessions) && sessions.TryGetInt32(out int count) && count > 0 ? count : 0;
            if (root.TryGetProperty("open", out JsonElement open) && open.ValueKind == JsonValueKind.Object
                && Guid.TryParse(Text(open, "id"), out Guid id)
                && open.TryGetProperty("number", out JsonElement number) && number.TryGetInt32(out int numbered)
                && Time(open, "started") is { } started
                && Time(open, "last") is { } last)
            {
                _open = new OpenSession(id, numbered, started, last);
            }
        }
        catch (Exception failed) when (failed is JsonException or InvalidOperationException)
        {
            _consent = AnalyticsConsent.Unknown;
            _player = null;
            _sessions = 0;
            _open = null;
            Log.Write(LogSeverity.Warning, Source, $"{FileName} could not be read, so the player is asked again: {failed.Message}");
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out JsonElement found) && found.ValueKind == JsonValueKind.String ? found.GetString() : null;

    private static DateTimeOffset? Time(JsonElement root, string name) =>
        DateTimeOffset.TryParse(Text(root, name), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset time) ? time : null;

    private void Save()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("consent", _consent switch
            {
                AnalyticsConsent.Granted => "granted",
                AnalyticsConsent.Denied => "denied",
                _ => "unknown",
            });
            if (_player is { } player)
            {
                writer.WriteString("player", player.ToString("D"));
            }

            writer.WriteNumber("sessions", _sessions);
            if (_open is { } open)
            {
                writer.WriteStartObject("open");
                writer.WriteString("id", open.Id.ToString("D"));
                writer.WriteNumber("number", open.Number);
                writer.WriteString("started", open.Started.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                writer.WriteString("last", open.Last.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        try
        {
            _write(System.Text.Encoding.UTF8.GetString(buffer.ToArray()));
        }
        catch (Exception failed) when (failed is not OutOfMemoryException)
        {
            Unkept($"could not be written: {failed.Message}");
        }
    }

    private void Unkept(string why)
    {
        if (!_saidUnkept)
        {
            _saidUnkept = true;
            Log.Write(LogSeverity.Warning, Source, $"{FileName} {why}; the player's answer and sessions are kept for this run only");
        }
    }
}

/// <summary>A session as it is kept while it goes: its id, its number, when it started and when it was last seen playing.</summary>
internal sealed record OpenSession(Guid Id, int Number, DateTimeOffset Started, DateTimeOffset Last);
