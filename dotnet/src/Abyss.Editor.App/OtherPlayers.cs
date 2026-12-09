using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Abyss.Core;

namespace Abyss.Editor.App;

/// <summary>
/// The players Play plays with besides the editor's, as Project Settings' Multiplayer says: each a copy of the game in a
/// window of its own, the program the editor last built of it, started as Play starts and closed at Stop.
/// </summary>
/// <remarks>
/// Connected automatically, the editor's Play hosts on a port the system picks, and each copy is started joining it
/// (<c>--join</c>, which a game's player takes before the game's code runs); otherwise each starts as a game on its own
/// does, and the game's code hosts and joins. A copy is the game as it was last built, which the editor's Play plays
/// too, its folder the project's. What each says in its log is said in the editor's Logs, from <c>player 2</c> and on,
/// the editor's own being the first.
/// </remarks>
internal static partial class OtherPlayers
{
    private const string Source = "play";

    /// <summary>The copies running, which Stop and the editor's end close.</summary>
    private static readonly List<Process> Running = [];

    static OtherPlayers() => AppDomain.CurrentDomain.ProcessExit += (_, _) => Stop();

    /// <summary>
    /// Starts the players <paramref name="settings"/> asks for besides the editor's: the program built beside
    /// <paramref name="built"/>, in the game's folder <paramref name="home"/>; hosting first where they connect by
    /// themselves. What cannot be done goes in <paramref name="notes"/>.
    /// </summary>
    internal static void Start(World world, MultiplayerSettings settings, string? built, string home, ICollection<string> notes)
    {
        Stop();
        world.Network.Simulate(settings.SimulatedPing / 1000f, settings.SimulatedLoss / 100f);
        int others = settings.PlayersInPlay - 1;
        if (others < 1)
        {
            return;
        }

        string? program = built is null ? null : ProgramOf(built);
        if (program is null || !File.Exists(program))
        {
            notes.Add("the game has not been built into a program yet, so it plays with no other players");
            return;
        }

        string? join = null;
        if (settings.ConnectAutomatically)
        {
            world.Network.Host(port: 0, maxPlayers: Math.Max(settings.PlayersInPlay, 8));
            join = $"127.0.0.1:{world.Network.Port}";
        }

        for (int player = 0; player < others; player++)
        {
            // Its console is the editor's to keep closed: the game's window is the copy.
            var start = new ProcessStartInfo(program)
            {
                WorkingDirectory = home,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            if (join is not null)
            {
                start.ArgumentList.Add("--join");
                start.ArgumentList.Add(join);
            }

            if (settings.SimulatedPing > 0 || settings.SimulatedLoss > 0)
            {
                start.ArgumentList.Add("--ping");
                start.ArgumentList.Add(settings.SimulatedPing.ToString(System.Globalization.CultureInfo.InvariantCulture));
                start.ArgumentList.Add("--loss");
                start.ArgumentList.Add(settings.SimulatedLoss.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            try
            {
                if (Process.Start(start) is { } started)
                {
                    // The editor's own player is the first.
                    string source = $"player {player + 2}";
                    started.OutputDataReceived += (_, said) => Heard(source, said.Data);
                    started.ErrorDataReceived += (_, said) => Heard(source, said.Data);
                    started.BeginOutputReadLine();
                    started.BeginErrorReadLine();
                    Running.Add(started);
                }
            }
            catch (Win32Exception refused)
            {
                notes.Add($"another player could not be started: {refused.Message}");
                return;
            }
        }

        Log.Write(LogSeverity.Info, Source, join is null
            ? $"{others} other {(others == 1 ? "player" : "players")} started, to host or join as the game says"
            : $"{others} other {(others == 1 ? "player" : "players")} started, joining {join}");
    }

    /// <summary>Closes every copy started: what Stop does, and the editor as it ends.</summary>
    internal static void Stop()
    {
        foreach (Process running in Running)
        {
            try
            {
                if (!running.HasExited)
                {
                    running.Kill(entireProcessTree: true);
                }
            }
            catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
            {
                // Closed by the person already, or gone with its window.
            }

            running.Dispose();
        }

        Running.Clear();
    }

    /// <summary>A line a player's copy wrote, said in the editor's Logs from <paramref name="source"/>; nothing for none.</summary>
    private static void Heard(string source, string? line)
    {
        if (line is { Length: > 0 } && Read(line) is (LogSeverity severity, string message))
        {
            Log.Write(severity, source, message);
        }
    }

    /// <summary>
    /// What a line of a game's log says - its time, its level and then what it is about and says - as a severity and the
    /// rest; a line of another shape whole, as information; null for a blank one.
    /// </summary>
    internal static (LogSeverity Severity, string Message)? Read(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        Match found = LogLine().Match(line);
        if (!found.Success)
        {
            return (LogSeverity.Info, line.Trim());
        }

        LogSeverity severity = found.Groups[1].Value switch
        {
            "ERROR" => LogSeverity.Error,
            "WARN" => LogSeverity.Warning,
            _ => LogSeverity.Info,
        };
        return (severity, found.Groups[2].Value);
    }

    /// <summary>A line of a game's log: its time, its level, the rest.</summary>
    [GeneratedRegex(@"^\S+\s+(TRACE|DEBUG|INFO|WARN|ERROR)\s+(.*)$")]
    private static partial Regex LogLine();

    /// <summary>The program built beside a game's assembly: <c>Game.exe</c> beside <c>Game.dll</c>, or <c>Game</c> elsewhere than Windows.</summary>
    internal static string ProgramOf(string built) =>
        OperatingSystem.IsWindows() ? Path.ChangeExtension(built, ".exe") : Path.ChangeExtension(built, null);
}
