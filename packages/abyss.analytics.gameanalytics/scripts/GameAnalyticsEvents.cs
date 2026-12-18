using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Abyss.Analytics.GameAnalytics;

/// <summary>
/// An event as it waits to be sent: when it happened, in seconds since 1970 by the device's clock, and
/// the rest of its JSON object, which follows its <c>client_ts</c>.
/// </summary>
/// <remarks>
/// Its time is moved to the server's clock as it is sent, by how far the device's clock was from it
/// when the game started (<see cref="Sent"/>): GameAnalytics orders a player's events by their times,
/// which a device whose clock is wrong would mix up.
/// </remarks>
/// <param name="Time">When it happened, in seconds since 1970 by the device's clock.</param>
/// <param name="Rest">Its JSON object after its <c>client_ts</c>: from the comma that follows it to its end.</param>
internal readonly record struct GameAnalyticsEvent(long Time, string Rest)
{
    private const string Start = "{\"client_ts\":";

    /// <summary>The event as it is sent, its time moved by <paramref name="offset"/> seconds: the server's clock less the device's.</summary>
    internal string Sent(long offset) => Start + (Time + offset).ToString(CultureInfo.InvariantCulture) + Rest;

    /// <summary>The event as the queue's file keeps it, a line of its own, at the device's time.</summary>
    internal string Line => Sent(0);

    /// <summary>The event a line of the queue's file keeps; null for a line that is none.</summary>
    internal static GameAnalyticsEvent? Read(string line)
    {
        if (!line.StartsWith(Start, StringComparison.Ordinal))
        {
            return null;
        }

        int comma = line.IndexOf(',', Start.Length);
        if (comma < 0 || !long.TryParse(line.AsSpan(Start.Length, comma - Start.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long time))
        {
            return null;
        }

        try
        {
            using var whole = JsonDocument.Parse(line);
            if (whole.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return new GameAnalyticsEvent(time, line[comma..]);
    }
}

/// <summary>
/// The game's events as GameAnalytics takes them: a session's start and end, the standard events as
/// GameAnalytics' own kinds, and any other as a design event with its fields.
/// </summary>
/// <remarks>
/// GameAnalytics refuses an event whose names have any but English letters, digits, spaces and
/// <c>- _ . ( ) ! ?</c>, or are longer than 64: a level, a currency's category or an item, a product,
/// is sent with any other character written <c>_</c>, cut at 64, and <c>unknown</c> for none. A
/// currency is its letters alone, as GameAnalytics takes only those.
/// </remarks>
internal static class GameAnalyticsEvents
{
    /// <summary>What every event says it was sent with: GameAnalytics' REST API, as an engine of its own.</summary>
    internal const string SdkVersion = "rest api v2";

    /// <summary>The version of GameAnalytics' events.</summary>
    private const int Version = 2;

    private const int MostPartLength = 64;
    private const int MostBuildLength = 32;
    private const int MostTextLength = 256;

    /// <summary>The longest session GameAnalytics takes, in seconds: two days.</summary>
    private const long MostSessionLength = 172_800;

    /// <summary>The design event's field GameAnalytics charts as its value: a number field named <c>value</c>.</summary>
    internal const string ValueField = "value";

    /// <summary>A session started: GameAnalytics' <c>user</c> event.</summary>
    internal static GameAnalyticsEvent User(AnalyticsSession session, GameAnalyticsDevice device, string build) =>
        Write("user", session, session.Started, device, build, null);

    /// <summary>A session ended, <paramref name="length"/> long: GameAnalytics' <c>session_end</c> event.</summary>
    internal static GameAnalyticsEvent SessionEnd(AnalyticsSession session, TimeSpan length, DateTimeOffset ended, GameAnalyticsDevice device, string build) =>
        Write("session_end", session, ended, device, build, writer =>
            writer.WriteNumber("length", Math.Clamp((long)length.TotalSeconds, 0, MostSessionLength)));

    /// <summary>An event of the game's own: a design event of its name, its fields as GameAnalytics' custom fields, and a number named <c>value</c> as its value.</summary>
    internal static GameAnalyticsEvent Design(AnalyticsRecord sent, GameAnalyticsDevice device, string build) =>
        Write("design", sent.Session, sent.Sent, device, build, writer =>
        {
            writer.WriteString("event_id", sent.Name);
            AnalyticsField[] custom = [.. sent.Fields.Where(field => !IsValue(field))];
            if (sent.Fields.FirstOrDefault(IsValue) is { Name: not null } value)
            {
                writer.WriteNumber("value", Number(value.Value));
            }

            if (custom.Length > 0)
            {
                writer.WriteStartObject("custom_fields");
                foreach (AnalyticsField field in custom)
                {
                    switch (field.Value)
                    {
                        case long whole:
                            writer.WriteNumber(field.Name, whole);
                            break;
                        case double number:
                            writer.WriteNumber(field.Name, number);
                            break;
                        case bool flag:
                            // GameAnalytics takes text and numbers alone.
                            writer.WriteString(field.Name, flag ? "true" : "false");
                            break;
                        case string text when text.Length > 0:
                            writer.WriteString(field.Name, Cut(text, MostTextLength));
                            break;
                    }
                }

                writer.WriteEndObject();
            }
        });

    /// <summary>A level started, completed or failed: GameAnalytics' <c>progression</c> event, with how many times it was tried where it ended.</summary>
    /// <param name="sent">The event.</param>
    /// <param name="status"><c>Start</c>, <c>Complete</c> or <c>Fail</c>.</param>
    /// <param name="progression">The level, as <see cref="Level"/> makes it.</param>
    /// <param name="score">The score, or none.</param>
    /// <param name="attempt">How many times it was tried, this one too; none for a start.</param>
    /// <param name="device">The device.</param>
    /// <param name="build">The game's version.</param>
    internal static GameAnalyticsEvent Progression(AnalyticsRecord sent, string status, string progression, int? score, int? attempt, GameAnalyticsDevice device, string build) =>
        Write("progression", sent.Session, sent.Sent, device, build, writer =>
        {
            writer.WriteString("event_id", status + ":" + progression);
            if (attempt is { } tries)
            {
                writer.WriteNumber("attempt_num", tries);
            }

            if (score is { } scored)
            {
                writer.WriteNumber("score", scored);
            }
        });

    /// <summary>A currency earned or spent: GameAnalytics' <c>resource</c> event, spent as a negative amount.</summary>
    internal static GameAnalyticsEvent Resource(AnalyticsRecord sent, bool earned, string currency, double amount, string category, string item, GameAnalyticsDevice device, string build) =>
        Write("resource", sent.Session, sent.Sent, device, build, writer =>
        {
            writer.WriteString("event_id", $"{(earned ? "Source" : "Sink")}:{Currency(currency)}:{Part(category)}:{Part(item)}");
            double magnitude = double.IsFinite(amount) ? Math.Abs(amount) : 0;
            writer.WriteNumber("amount", earned ? magnitude : -magnitude);
        });

    /// <summary>A purchase with real money: GameAnalytics' <c>business</c> event, its price in the currency's cents.</summary>
    /// <param name="sent">The event.</param>
    /// <param name="purchased">The purchase.</param>
    /// <param name="transaction">How many purchases the player made, this one too.</param>
    /// <param name="device">The device.</param>
    /// <param name="build">The game's version.</param>
    internal static GameAnalyticsEvent Business(AnalyticsRecord sent, Purchased purchased, long transaction, GameAnalyticsDevice device, string build) =>
        Write("business", sent.Session, sent.Sent, device, build, writer =>
        {
            writer.WriteString("event_id", $"{Part(purchased.Category)}:{Part(purchased.Product)}");
            writer.WriteNumber("amount", (long)Math.Round(purchased.Price * 100m, MidpointRounding.AwayFromZero));
            writer.WriteString("currency", (purchased.Currency ?? string.Empty).Trim().ToUpperInvariant());
            writer.WriteNumber("transaction_num", transaction);
        });

    /// <summary>A level as GameAnalytics' progression takes it: up to three levels deep, written <c>world 1:level 3</c>, each part cleaned.</summary>
    internal static string Level(string? level)
    {
        string[] parts = (level ?? string.Empty).Split(':');
        if (parts.Length > 3)
        {
            parts = [parts[0], parts[1], string.Join('_', parts[2..])];
        }

        return string.Join(':', parts.Select(Part));
    }

    /// <summary>A name as GameAnalytics takes it: English letters, digits, spaces and <c>- _ . ( ) ! ?</c>, the rest written <c>_</c>, at most 64 long, <c>unknown</c> for none.</summary>
    internal static string Part(string? text)
    {
        string trimmed = (text ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            return GameAnalyticsDevice.Unknown;
        }

        var part = new StringBuilder(Math.Min(trimmed.Length, MostPartLength));
        foreach (char each in trimmed)
        {
            if (part.Length == MostPartLength)
            {
                break;
            }

            part.Append(char.IsAsciiLetterOrDigit(each) || each is ' ' or '-' or '_' or '.' or '(' or ')' or '!' or '?' ? each : '_');
        }

        return part.ToString();
    }

    /// <summary>A currency as GameAnalytics takes it: its English letters alone, at most 64, <c>unknown</c> for none.</summary>
    internal static string Currency(string? text)
    {
        string letters = new([.. (text ?? string.Empty).Where(char.IsAsciiLetter).Take(MostPartLength)]);
        return letters.Length == 0 ? GameAnalyticsDevice.Unknown : letters;
    }

    /// <summary>The game's version as GameAnalytics takes it: at most 32 long.</summary>
    internal static string Build(string? version) => Cut((version ?? string.Empty).Trim(), MostBuildLength);

    private static bool IsValue(AnalyticsField field) =>
        field.Name == ValueField && field.Value is long or double;

    private static double Number(object value) => value switch
    {
        long whole => whole,
        double number => number,
        _ => 0,
    };

    /// <summary><paramref name="text"/> at most <paramref name="length"/> long, never cut between a surrogate pair's halves.</summary>
    private static string Cut(string text, int length)
    {
        if (text.Length <= length)
        {
            return text;
        }

        return char.IsHighSurrogate(text[length - 1]) ? text[..(length - 1)] : text[..length];
    }

    /// <summary>An event of <paramref name="category"/>: what every event says, then what its own adds.</summary>
    private static GameAnalyticsEvent Write(string category, AnalyticsSession session, DateTimeOffset at, GameAnalyticsDevice device, string build, Action<Utf8JsonWriter>? own)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("category", category);
            writer.WriteNumber("v", Version);
            writer.WriteString("user_id", session.Player.ToString("D"));
            writer.WriteString("sdk_version", SdkVersion);
            writer.WriteString("os_version", device.OsVersion);
            writer.WriteString("manufacturer", device.Manufacturer);
            writer.WriteString("device", device.Model);
            writer.WriteString("platform", device.Platform);
            writer.WriteString("session_id", session.Id.ToString("D"));
            writer.WriteNumber("session_num", session.Number);
            if (build.Length > 0)
            {
                writer.WriteString("build", build);
            }

            own?.Invoke(writer);
            writer.WriteEndObject();
        }

        string json = Encoding.UTF8.GetString(buffer.WrittenSpan);
        return new GameAnalyticsEvent(at.ToUnixTimeSeconds(), "," + json[1..]);
    }
}
