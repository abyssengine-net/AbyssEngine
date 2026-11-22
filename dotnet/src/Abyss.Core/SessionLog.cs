using System.Globalization;
using System.Text;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>An earlier run that didn't end normally: its process crashed, froze, or was ended from outside.</summary>
/// <param name="Log">The path of its log file.</param>
/// <param name="Version">The version it ran, as its log's first line says.</param>
/// <param name="Started">When it began.</param>
/// <param name="Froze">Whether its engine thread was frozen when it ended, in a frame that had run for 10 seconds or more.</param>
public sealed record EndedSession(string Log, string Version, DateTimeOffset Started, bool Froze);

/// <summary>
/// Writes the log to a file for this run, and finds the earlier runs that didn't end normally. The editor and a built
/// game begin a session when they start.
/// </summary>
/// <remarks>
/// Each run's log is <c>&lt;name&gt;-&lt;time it began&gt;.log</c> in the folder given, and the newest few are kept.
/// Warnings and errors are written right away, other lines within a second. A panic is written with its stack, and so
/// is an exception that nothing catches, after <see cref="CatchUnhandled"/>. A frame that runs for 10 seconds is
/// written as frozen, and the next run's <see cref="Ended"/> says so.
/// </remarks>
public static unsafe class SessionLog
{
    /// <summary>How many log files of a name the folder keeps, the new one included.</summary>
    public const int Keep = 5;

    private static int s_caught;

    /// <summary>
    /// Begins the session in <paramref name="folder"/>, naming its files <paramref name="name"/> and writing
    /// <paramref name="version"/> as the log's first line. Ends a session already begun in the process.
    /// </summary>
    /// <param name="folder">The folder for the log and its marker, created if needed.</param>
    /// <param name="name">The start of the files' names, such as <c>editor</c> or <c>player</c>.</param>
    /// <param name="version">What is running, written as the log's first line.</param>
    /// <param name="keep">How many log files of the name to keep.</param>
    /// <returns>The earlier runs of the name that didn't end normally, oldest first. <see cref="Ended"/> returns them too.</returns>
    /// <exception cref="AbyssException">The folder, the log or the marker couldn't be created.</exception>
    public static IReadOnlyList<EndedSession> Begin(string folder, string name, string version, int keep = Keep)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(version);
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, 1);

        AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_session_begin(folder, name, version, (uint)keep), nameof(AbyssFfi.abyss_session_begin));
        return Ended;
    }

    /// <summary>The earlier runs that <see cref="Begin"/> found hadn't ended normally, oldest first; empty before it.</summary>
    public static IReadOnlyList<EndedSession> Ended
    {
        get
        {
            List<EndedSession> ended = [];
            foreach (string line in Text(log: false).Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Split('\t', 4) is [string froze, string started, string version, string log]
                    && long.TryParse(started, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms))
                {
                    ended.Add(new EndedSession(log, version, DateTimeOffset.FromUnixTimeMilliseconds(ms), froze == "1"));
                }
            }

            return ended;
        }
    }

    /// <summary>The path of the session's log file, or null before <see cref="Begin"/>.</summary>
    public static string? Path => Text(log: true) is { Length: > 0 } path ? path : null;

    /// <summary>Writes the lines the log holds back to its file now, before something that may end the process.</summary>
    public static void Flush() => AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_session_flush(), nameof(AbyssFfi.abyss_session_flush));

    /// <summary>Ends the session normally: flushes its log and deletes its marker, so the next run doesn't report it.</summary>
    public static void End() => AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_session_end(), nameof(AbyssFfi.abyss_session_end));

    /// <summary>
    /// Writes each exception that nothing catches to the log and flushes it, before .NET ends the process, and each
    /// failed task that nothing awaited. Calls after the first do nothing.
    /// </summary>
    /// <param name="source">The source the lines are written under, such as <c>editor</c> or <c>game</c>.</param>
    public static void CatchUnhandled(string source)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        if (Interlocked.Exchange(ref s_caught, 1) == 1)
        {
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, unhandled) =>
        {
            Log.Write(LogSeverity.Error, source, $"an exception nothing caught ends the process: {unhandled.ExceptionObject}");
            Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, unobserved) =>
            Log.Write(LogSeverity.Error, source, $"a task failed and nothing awaited it: {unobserved.Exception}");
    }

    // The ended sessions' text, or the log's path: asked with no room to learn how much, then given it.
    private static string Text(bool log)
    {
        uint written;
        Call(log, null, 0, &written);
        if (written == 0)
        {
            return string.Empty;
        }

        byte[] bytes = new byte[written];
        fixed (byte* buffer = bytes)
        {
            Call(log, buffer, written, &written);
        }

        return Encoding.UTF8.GetString(bytes, 0, (int)Math.Min(written, (uint)bytes.Length));
    }

    private static void Call(bool log, byte* buffer, uint capacity, uint* written)
    {
        if (log)
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_session_log(buffer, capacity, written), nameof(AbyssFfi.abyss_session_log));
        }
        else
        {
            AbyssFfi.ThrowIfFailed(AbyssFfi.abyss_session_ended(buffer, capacity, written), nameof(AbyssFfi.abyss_session_ended));
        }
    }
}
