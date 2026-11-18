using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A simulated device Xcode has: its identity, its name, the iOS it runs and whether it is started, as <c>simctl list</c> says.</summary>
/// <param name="Udid">What simctl names it by.</param>
/// <param name="Name">What it is, <c>iPhone 16e</c>.</param>
/// <param name="System">The iOS it runs, <c>26.1</c>.</param>
/// <param name="State">What simctl says of it: <c>Booted</c>, <c>Shutdown</c>.</param>
public sealed record IOSSimulator(string Udid, string Name, string System, string State)
{
    /// <summary>Whether it is started already.</summary>
    public bool Booted => State == "Booted";

    /// <summary>Whether it is an iPhone, which a game is played on first, rather than an iPad.</summary>
    public bool IPhone => Name.StartsWith("iPhone", StringComparison.Ordinal);
}

/// <summary>
/// Build And Run for the iOS Simulator: the app installed on a simulated iPhone, the game started on
/// it, and what it writes said in the Console as it plays, until it ends or the next Build And Run.
/// </summary>
/// <remarks>
/// <para>
/// <b>With <c>simctl</c></b>, Xcode's, with <c>DEVELOPER_DIR</c> naming the Xcode the build used:
/// the iPhone already started, else the one Apple's newest small iPhone stands for,
/// <see cref="Preferred"/>, else the newest iPhone, else any; started and shown in Simulator; the app
/// installed over the one there, and started again.
/// </para>
/// <para>
/// <b>Its output</b> goes to two files in the simulated device's own folder, which the Simulator
/// lets it write, where <c>simctl launch --console</c> would end the game with the editor's
/// following of it. The game is a process of this Mac's, so it is watched as one, and the files
/// are read as they grow: the engine's log on standard error, an error and a warning as its levels
/// say them, and the game's own lines on standard output.
/// </para>
/// <para>
/// Off the interface thread, from start to end; the Console takes a line from any thread.
/// </para>
/// </remarks>
public sealed partial class IOSRunner : IDisposable
{
    /// <summary>What the Console says the game's lines come from.</summary>
    public const string Source = "ios";

    /// <summary>The simulated iPhone a game is played on where none is started: the smallest of Apple's current iPhones.</summary>
    public const string Preferred = "iPhone 16e";

    private readonly Lock _lock = new();
    private CancellationTokenSource? _playing;

    /// <summary>
    /// Installs <paramref name="app"/> on a simulated iPhone and starts it, what it writes said in the
    /// Console as it plays; the game an earlier call started stops being followed.
    /// </summary>
    /// <param name="tools">The Xcode whose Simulator it is played in.</param>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="identifier">Its bundle identifier, which the Simulator starts it by.</param>
    /// <param name="name">What the game is called, as the Console says it.</param>
    public void Run(IOSTools tools, string app, string identifier, string name)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentException.ThrowIfNullOrEmpty(app);
        ArgumentException.ThrowIfNullOrEmpty(identifier);

        CancellationToken stop;
        lock (_lock)
        {
            _playing?.Cancel();
            _playing?.Dispose();
            _playing = new CancellationTokenSource();
            stop = _playing.Token;
        }

        _ = Task.Run(() => Play(tools.Developer, app, identifier, name, stop), stop);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (_lock)
        {
            _playing?.Cancel();
            _playing?.Dispose();
            _playing = null;
        }
    }

    /// <summary>The simulated devices <c>simctl list devices available -j</c> says there are, each with the iOS it runs; none of another system's.</summary>
    /// <exception cref="JsonException">It is not what simctl says.</exception>
    public static IReadOnlyList<IOSSimulator> Simulators(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using JsonDocument document = JsonDocument.Parse(json);
        var simulators = new List<IOSSimulator>();
        if (!document.RootElement.TryGetProperty("devices", out JsonElement runtimes))
        {
            return simulators;
        }

        // Each runtime by its identifier, com.apple.CoreSimulator.SimRuntime.iOS-26-1, which names its system.
        foreach (JsonProperty runtime in runtimes.EnumerateObject())
        {
            string prefix = "com.apple.CoreSimulator.SimRuntime.iOS-";
            if (!runtime.Name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            string system = runtime.Name[prefix.Length..].Replace('-', '.');
            foreach (JsonElement device in runtime.Value.EnumerateArray())
            {
                if (Text(device, "udid") is { } udid && Text(device, "name") is { } name)
                {
                    simulators.Add(new IOSSimulator(udid, name, system, Text(device, "state") ?? string.Empty));
                }
            }
        }

        return simulators;

        static string? Text(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    /// <summary>
    /// The simulated device a game is played on: an iPhone started already; else <see cref="Preferred"/>
    /// on the newest iOS that has it; else the newest iPhone; else anything started, then anything;
    /// null for none.
    /// </summary>
    public static IOSSimulator? Chosen(IReadOnlyList<IOSSimulator> simulators)
    {
        ArgumentNullException.ThrowIfNull(simulators);

        IEnumerable<IOSSimulator> newest = simulators.OrderByDescending(simulator => Version.TryParse(simulator.System, out Version? version) ? version : new Version(0, 0));
        return newest.FirstOrDefault(simulator => simulator.IPhone && simulator.Booted)
            ?? newest.FirstOrDefault(simulator => simulator.Name == Preferred)
            ?? newest.FirstOrDefault(simulator => simulator.IPhone)
            ?? newest.FirstOrDefault(simulator => simulator.Booted)
            ?? newest.FirstOrDefault();
    }

    /// <summary>
    /// A line the engine's log wrote on standard error as the Console says it: its level made a
    /// severity — an error for <c>ERROR</c>, a warning for <c>WARN</c> — and its text after the level,
    /// the terminal's colors taken out; a line with no level, a stack trace's say, as information;
    /// null for an empty one.
    /// </summary>
    public static (LogSeverity Severity, string Text)? Line(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        string plain = Colors().Replace(line, string.Empty).TrimEnd();
        if (plain.Length == 0)
        {
            return null;
        }

        // "2026-11-18T01:13:43.059873Z ERROR bevy_gilrs: Failed to start Gilrs", the level padded.
        Match leveled = Leveled().Match(plain);
        if (!leveled.Success)
        {
            return (LogSeverity.Info, plain);
        }

        LogSeverity severity = leveled.Groups["level"].Value switch
        {
            "ERROR" => LogSeverity.Error,
            "WARN" => LogSeverity.Warning,
            _ => LogSeverity.Info,
        };
        return (severity, leveled.Groups["text"].Value);
    }

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Colors();

    [GeneratedRegex(@"^\S+Z\s+(?<level>ERROR|WARN|INFO|DEBUG|TRACE)\s+(?<text>.*)$")]
    private static partial Regex Leveled();

    /// <summary>The whole of Build And Run in the Simulator, said in the Console as it goes.</summary>
    private static void Play(string developer, string app, string identifier, string name, CancellationToken stop)
    {
        try
        {
            IOSSimulator? simulator = Chosen(Simulators(Ran(developer, ["simctl", "list", "devices", "available", "-j"], stop).Output));
            if (simulator is null)
            {
                Log.Write(LogSeverity.Error, Source, "Xcode has no simulated iPhone to play the game on: add the iOS platform in Xcode > Settings > Components, then Build And Run again");
                return;
            }

            if (!simulator.Booted)
            {
                Log.Write(LogSeverity.Info, Source, $"starting the {simulator.Name} simulator, iOS {simulator.System}");
                (int booted, _, string bootErrors) = Ran(developer, ["simctl", "boot", simulator.Udid], stop);
                if (booted != 0 && !bootErrors.Contains("current state: Booted", StringComparison.Ordinal))
                {
                    Log.Write(LogSeverity.Error, Source, $"the {simulator.Name} simulator could not be started: {bootErrors.Trim()}");
                    return;
                }
            }

            // Simulator's window, on the device the game is played on.
            Ran("/usr/bin/open", ["-a", Path.Combine(developer, "Applications", "Simulator.app"), "--args", "-CurrentDeviceUDID", simulator.Udid], stop, developer);

            Log.Write(LogSeverity.Info, Source, $"installing {Path.GetFileName(app)} on the {simulator.Name} simulator");
            (int installed, _, string installErrors) = Ran(developer, ["simctl", "install", simulator.Udid, app], stop);
            if (installed != 0)
            {
                Log.Write(LogSeverity.Error, Source, $"{name} could not be installed on the {simulator.Name} simulator: {installErrors.Trim()}");
                return;
            }

            // What it writes, into files of the simulated device's own, which it may write to.
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Developer", "CoreSimulator", "Devices", simulator.Udid, "data", "tmp");
            Directory.CreateDirectory(folder);
            string output = Path.Combine(folder, identifier + ".out.log");
            string errors = Path.Combine(folder, identifier + ".err.log");
            File.WriteAllText(output, string.Empty);
            File.WriteAllText(errors, string.Empty);

            (int launched, string launchOutput, string launchErrors) = Ran(
                developer,
                ["simctl", "launch", "--terminate-running-process", $"--stdout={output}", $"--stderr={errors}", simulator.Udid, identifier],
                stop);

            // "net.example.game: 12345", the game's process on this Mac.
            string said = launchOutput.Trim();
            if (launched != 0 || !int.TryParse(said[(said.LastIndexOf(' ') + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
            {
                Log.Write(LogSeverity.Error, Source, $"{name} was installed on the {simulator.Name} simulator but could not be started: {(launchErrors + " " + launchOutput).Trim()}");
                return;
            }

            Log.Write(LogSeverity.Info, Source, $"playing {name} on the {simulator.Name} simulator");
            Follow(pid, output, errors, name, simulator.Name, stop);
        }
        catch (Exception failed) when (failed is IOException or Win32Exception or InvalidOperationException or JsonException or UnauthorizedAccessException)
        {
            Log.Write(LogSeverity.Error, Source, $"{name} could not be run in the Simulator: {failed.Message}");
        }
        catch (OperationCanceledException)
        {
            // The next Build And Run, or the editor closing.
        }
    }

    /// <summary>Says what the game writes in the Console until its process ends, or it is told to stop.</summary>
    private static void Follow(int pid, string output, string errors, string name, string device, CancellationToken stop)
    {
        using var standard = new Tail(output);
        using var logged = new Tail(errors);
        while (!stop.IsCancellationRequested)
        {
            // Asked before the files are read, so that what it wrote as it ended is read too.
            bool ended = !Running(pid);
            foreach (string line in logged.Lines(ended))
            {
                if (Line(line) is { } said)
                {
                    Log.Write(said.Severity, Source, said.Text);
                }
            }

            foreach (string line in standard.Lines(ended))
            {
                Log.Write(LogSeverity.Info, Source, line);
            }

            if (ended)
            {
                Log.Write(LogSeverity.Info, Source, $"{name} ended on the {device} simulator");
                return;
            }

            stop.WaitHandle.WaitOne(250);
        }
    }

    /// <summary>A file another process is writing, read as it grows a whole line at a time: the end of a line not written yet waits for the rest of it.</summary>
    internal sealed class Tail : IDisposable
    {
        private readonly StreamReader _reader;
        private readonly char[] _buffer = new char[8192];
        private string _partial = string.Empty;

        /// <param name="path">The file, which is there.</param>
        public Tail(string path) =>
            _reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));

        /// <summary>The lines written whole since the last call; with <paramref name="last"/>, the unfinished one at the end too, as nothing more will come.</summary>
        public IReadOnlyList<string> Lines(bool last = false)
        {
            var text = new System.Text.StringBuilder(_partial);
            int read;
            while ((read = _reader.Read(_buffer, 0, _buffer.Length)) > 0)
            {
                text.Append(_buffer, 0, read);
            }

            string[] lines = text.ToString().Split('\n');
            _partial = last ? string.Empty : lines[^1];
            IEnumerable<string> whole = last ? lines : lines[..^1];
            return [.. whole.Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0)];
        }

        /// <inheritdoc/>
        public void Dispose() => _reader.Dispose();
    }

    /// <summary>Whether this Mac's process <paramref name="pid"/> is still there: a game in the Simulator is one.</summary>
    private static bool Running(int pid)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Runs one of Xcode's tools through <c>xcrun</c>, with the Xcode named, to its end, both its outputs read; ended where it is told to stop.</summary>
    private static (int ExitCode, string Output, string Errors) Ran(string developer, string[] arguments, CancellationToken stop) =>
        Ran("/usr/bin/xcrun", arguments, stop, developer);

    /// <summary>Runs <paramref name="tool"/> to its end with <c>DEVELOPER_DIR</c> naming the Xcode, both its outputs read; ended where it is told to stop.</summary>
    private static (int ExitCode, string Output, string Errors) Ran(string tool, string[] arguments, CancellationToken stop, string developer)
    {
        var start = new ProcessStartInfo(tool)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DEVELOPER_DIR"] = developer;
        using Process process = Process.Start(start) ?? throw new IOException($"{tool} could not be started");
        using CancellationTokenRegistration stopping = stop.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
            {
                // It ended on its own.
            }
        });
        Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        stop.ThrowIfCancellationRequested();
        return (process.ExitCode, output, errors.Result);
    }
}
