using System.Buffers;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>How serious a message is.</summary>
/// <remarks>
/// The three a log panel filters on, numbered as the engine numbers them. Bevy has two finer
/// levels, debug and trace, which its default filter leaves out; when <c>RUST_LOG</c> lets them
/// through they arrive as <see cref="Info"/>.
/// </remarks>
public enum LogSeverity
{
    /// <summary>Something worth knowing.</summary>
    Info = 2,

    /// <summary>Something that is probably not what was meant.</summary>
    Warning = 3,

    /// <summary>Something that failed.</summary>
    Error = 4,
}

/// <summary>One thing that was said.</summary>
/// <param name="Sequence">Its place in the stream, counting from one. Never reused.</param>
/// <param name="Severity">How serious it is.</param>
/// <param name="Time">When it was said.</param>
/// <param name="Source">
/// Who said it: the Rust module a message of Bevy's or a library's came from -
/// <c>bevy_asset::server</c> - or the name a writer gave, which is <see cref="Log.Game"/> for a
/// script's.
/// </param>
/// <param name="Message">What was said, with any fields it carried after it as <c>name=value</c>.</param>
public sealed record LogEntry(long Sequence, LogSeverity Severity, DateTimeOffset Time, string Source, string Message);

/// <summary>
/// The engine's log: what Bevy, its libraries, the editor and the game have logged.
/// </summary>
/// <remarks>
/// There is one stream, the engine's. A message written here goes where Bevy's go: into the log the
/// engine keeps, which the editor's Logs panel reads, and to standard error in Bevy's line format, so
/// a game run from a terminal prints what it showed in the editor, and both kinds of message arrive
/// in order. Safe from any thread, including parallel systems; it needs no <see cref="World"/>, since
/// the engine keeps the log for the whole process.
/// </remarks>
public static class Log
{
    /// <summary>The source a script's message is written under.</summary>
    public const string Game = "game";

    /// <summary>Whether the native library has been checked against these bindings.</summary>
    private static volatile bool _checked;

    /// <summary>Says something worth knowing, as the game.</summary>
    public static void Info(string message) => Write(LogSeverity.Info, Game, message);

    /// <summary>Says something that is probably not what was meant, as the game.</summary>
    public static void Warning(string message) => Write(LogSeverity.Warning, Game, message);

    /// <summary>Says something failed, as the game.</summary>
    public static void Error(string message) => Write(LogSeverity.Error, Game, message);

    /// <summary>Says something worth knowing, as the game, written from an interpolated string without making one: <c>Log.Info($"Score: {score}")</c>.</summary>
    public static void Info(ref LogTextHandler message) => Write(LogSeverity.Info, Game, ref message);

    /// <summary>Says something that is probably not what was meant, as the game, written from an interpolated string without making one.</summary>
    public static void Warning(ref LogTextHandler message) => Write(LogSeverity.Warning, Game, ref message);

    /// <summary>Says something failed, as the game, written from an interpolated string without making one.</summary>
    public static void Error(ref LogTextHandler message) => Write(LogSeverity.Error, Game, ref message);

    /// <summary>Says something as <paramref name="source"/>, written from an interpolated string without making one.</summary>
    /// <param name="severity">How serious it is.</param>
    /// <param name="source">Who is speaking, as <see cref="Write(LogSeverity, string, string)"/> takes it.</param>
    /// <param name="message">What to say, written by the compiler from <c>$"..."</c>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not one of the three.</exception>
    public static void Write(LogSeverity severity, string source, ref LogTextHandler message)
    {
        try
        {
            Say(severity, source, message.Written);
        }
        finally
        {
            message.Free();
        }
    }

    /// <summary>Says something as <paramref name="source"/>.</summary>
    /// <param name="severity">How serious it is.</param>
    /// <param name="source">
    /// Who is speaking - <c>editor</c>, <c>schedule</c>, a subsystem of a game's. Kept with the
    /// message, and matched by <c>RUST_LOG</c> the way a Rust module path is.
    /// </param>
    /// <param name="message">What to say. Anything a string can hold, lines and all.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="severity"/> is not one of the three.</exception>
    public static void Write(LogSeverity severity, string source, string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        Say(severity, source, message);
    }

    /// <summary>Hands <paramref name="message"/> to the engine as UTF-8, through a buffer it borrows: what every writer comes to.</summary>
    private static unsafe void Say(LogSeverity severity, string source, scoped ReadOnlySpan<char> message)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (severity is not (LogSeverity.Info or LogSeverity.Warning or LogSeverity.Error))
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "not a severity the log has");
        }

        Check();

        // One buffer for both, source first. A lone surrogate becomes a replacement character
        // rather than bytes that are not UTF-8, which the engine would refuse.
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(source.Length + message.Length));

        try
        {
            int named = Encoding.UTF8.GetBytes(source, buffer);
            int said = Encoding.UTF8.GetBytes(message, buffer.AsSpan(named));

            fixed (byte* start = buffer)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_log_write((uint)severity, start, (uint)named, start + named, (uint)said));
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The sequence number of the newest entry, or zero while there is none.</summary>
    public static unsafe long Latest
    {
        get
        {
            Check();

            ulong latest;
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_log_latest(&latest));
            return (long)latest;
        }
    }

    private static void Check()
    {
        if (!_checked)
        {
            World.CheckAbi();
            _checked = true;
        }
    }
}

/// <summary>
/// Reads the engine's log from its own position, returning what was logged since.
/// </summary>
/// <remarks>
/// Reading removes nothing: any number of readers (the editor's Logs panel, a test) walk the same log
/// at their own pace, so none misses a message another read first. The engine keeps a few thousand
/// entries, and a reader that falls further behind finds the oldest gone and is told how many
/// (<see cref="Missed"/>). One reader per thread.
/// </remarks>
public sealed class LogReader
{
    /// <summary>Where the text of an entry is copied. Grown when an entry does not fit.</summary>
    private byte[] _text = new byte[1024];

    /// <summary>A reader from the oldest entry the engine still holds.</summary>
    /// <remarks>
    /// Which is what a log panel opened after the engine started wants: whatever Bevy said while
    /// the window was opening is still there to read.
    /// </remarks>
    public LogReader()
    {
    }

    private LogReader(long after) => Position = after;

    /// <summary>A reader that sees only what is said from now on.</summary>
    public static LogReader FromNow() => new(Log.Latest);

    /// <summary>The sequence number of the last entry read, or of where the reader started.</summary>
    public long Position { get; private set; }

    /// <summary>How many entries the engine let go of before this reader reached them.</summary>
    public long Missed { get; private set; }

    /// <summary>Reads what has been said since the last read, oldest first.</summary>
    /// <param name="into">Where to put what was read.</param>
    /// <param name="limit">The most to read in one go.</param>
    /// <returns>How many were read.</returns>
    public unsafe int Read(ICollection<LogEntry> into, int limit = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(into);

        int read = 0;

        while (read < limit)
        {
            NativeLogEntry entry;
            uint found;

            fixed (byte* text = _text)
            {
                AbyssFfi.ThrowIfFailed(
                    AbyssFfi.abyss_log_read((ulong)Position, &entry, text, (uint)_text.Length, &found));
            }

            if (found == 0)
            {
                break;
            }

            int target = (int)entry.TargetLength;
            int message = (int)entry.MessageLength;

            // The entry says how long it is and nothing was copied: grow and ask for it again.
            // If the engine let go of it in between, the next answer says so through Missed.
            if (target + message > _text.Length)
            {
                _text = new byte[Math.Max(target + message, _text.Length * 2)];
                continue;
            }

            Missed += (long)entry.Missed;
            Position = (long)entry.Sequence;

            into.Add(new LogEntry(
                Position,
                entry.Severity switch
                {
                    >= (uint)LogSeverity.Error => LogSeverity.Error,
                    (uint)LogSeverity.Warning => LogSeverity.Warning,
                    _ => LogSeverity.Info,
                },
                DateTimeOffset.FromUnixTimeMilliseconds(entry.UnixMilliseconds),
                Encoding.UTF8.GetString(_text, 0, target),
                Encoding.UTF8.GetString(_text, target, message)));

            read++;
        }

        return read;
    }
}
