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

/// <summary>An iPhone or an iPad this Mac knows, as <c>devicectl list devices</c> says it.</summary>
/// <param name="Identifier">What <c>devicectl</c> names it by.</param>
/// <param name="Name">What its owner called it: <c>Jane's iPhone</c>.</param>
/// <param name="Udid">Its UDID, which a provisioning profile lists it by.</param>
/// <param name="Model">What it is: <c>iPhone 16e</c>.</param>
/// <param name="Connected">Whether this Mac reaches it now, plugged in or on its network.</param>
/// <param name="DeveloperMode">Whether its Developer Mode is on, without which it starts no app a developer signed.</param>
/// <param name="Wired">Whether it is plugged in by USB, reached or not: a locked one is plugged in, and not reached.</param>
public sealed record IOSDevice(string Identifier, string Name, string Udid, string Model, bool Connected, bool DeveloperMode, bool Wired = false);

/// <summary>
/// Build And Run for iOS: installs the app on a simulated iPhone or on a connected iPhone or iPad,
/// starts the game, and shows its output in the Console until it ends or the next Build And Run.
/// </summary>
/// <remarks>
/// <para>
/// On the Simulator it uses Xcode's <c>simctl</c>, with <c>DEVELOPER_DIR</c> naming the Xcode the build
/// used. It picks the iPhone already booted, else the one <see cref="Preferred"/> names (Apple's newest
/// small iPhone), else the newest iPhone, else any; boots it and shows it in Simulator; and installs
/// the app over the old one and starts it.
/// </para>
/// <para>
/// Its output goes to two files in the simulated device's folder, since <c>simctl launch --console</c>
/// would end the game when the editor stops following it. The game is a process of this Mac, so it
/// is watched as one, and the files are read as they grow: the engine's log on standard error, with
/// errors and warnings at their levels, and the game's own lines on standard output.
/// </para>
/// <para>
/// On a device it uses <c>devicectl</c>: the first iPhone or iPad this Mac reaches, asking for
/// Developer Mode; it installs the app and starts it with its console, whose lines are logged as the
/// engine's log is.
/// </para>
/// <para>
/// Runs off the interface thread throughout; the Console takes lines from any thread.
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
    /// <param name="arguments">Its command line, such as <c>--content</c> and where to download its add-ons from; none for none.</param>
    /// <param name="picked">Told the name of the simulated device it is played on, once it is picked; on a thread of its own.</param>
    public void Run(IOSTools tools, string app, string identifier, string name, IReadOnlyList<string>? arguments = null, Action<string>? picked = null)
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

        IReadOnlyList<string> given = arguments ?? [];
        _ = Task.Run(() => Play(tools.Developer, app, identifier, name, given, picked, stop), stop);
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

    /// <summary>
    /// Installs <paramref name="app"/>, built for a device, on the iPhone or iPad plugged in, and starts
    /// it, what it writes said in the Console as it plays; the game an earlier call started stops
    /// being followed.
    /// </summary>
    /// <param name="tools">The Xcode whose <c>devicectl</c> reaches the device.</param>
    /// <param name="app">The app, its whole path.</param>
    /// <param name="identifier">Its bundle identifier, which the device starts it by.</param>
    /// <param name="name">What the game is called, as the Console says it.</param>
    /// <param name="arguments">Its command line, such as <c>--content</c> and where to download its add-ons from; none for none.</param>
    /// <param name="picked">Told the name of the device it is installed on, once it is picked; on a thread of its own.</param>
    public void RunOnDevice(IOSTools tools, string app, string identifier, string name, IReadOnlyList<string>? arguments = null, Action<string>? picked = null)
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

        IReadOnlyList<string> given = arguments ?? [];
        _ = Task.Run(() => PlayOnDevice(tools, app, identifier, name, given, picked, stop), stop);
    }

    /// <summary>The iPhones and iPads this Mac knows, as <c>devicectl list devices</c> writes them to a JSON file, the stable way it says them to a program.</summary>
    /// <exception cref="IOException"><c>devicectl</c> could not be run, or said nothing.</exception>
    public static IReadOnlyList<IOSDevice> Devices(IOSTools tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        string file = Path.Combine(Path.GetTempPath(), $"abyss-devices-{Guid.NewGuid():N}.json");
        try
        {
            (int exit, _, string errors) = Ran(tools.Developer, ["devicectl", "list", "devices", "-q", "-j", file], CancellationToken.None);
            if (exit != 0 || !File.Exists(file))
            {
                throw new IOException($"devicectl could not list the devices: {errors.Trim()}");
            }

            return Devices(File.ReadAllText(file));
        }
        catch (JsonException unread)
        {
            throw new IOException($"devicectl's list of devices could not be read: {unread.Message}", unread);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>The physical iPhones and iPads in <c>devicectl list devices -j</c>'s JSON, paired with this Mac; none of a watch, a TV or a simulated one.</summary>
    /// <exception cref="JsonException">It is not what devicectl writes.</exception>
    public static IReadOnlyList<IOSDevice> Devices(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        using JsonDocument document = JsonDocument.Parse(json);
        var devices = new List<IOSDevice>();
        if (!document.RootElement.TryGetProperty("result", out JsonElement result) || !result.TryGetProperty("devices", out JsonElement all))
        {
            return devices;
        }

        foreach (JsonElement device in all.EnumerateArray())
        {
            JsonElement hardware = Section(device, "hardwareProperties");
            JsonElement properties = Section(device, "deviceProperties");
            JsonElement connection = Section(device, "connectionProperties");
            if (Text(hardware, "platform") != "iOS" || Text(hardware, "reality") != "physical" || Text(connection, "pairingState") != "paired"
                || Text(device, "identifier") is not { } identifier || Text(hardware, "udid") is not { } udid)
            {
                continue;
            }

            string model = Text(hardware, "marketingName") ?? Text(hardware, "deviceType") ?? "iOS device";
            devices.Add(new IOSDevice(
                identifier,
                Text(properties, "name") ?? model,
                udid,
                model,
                Text(connection, "tunnelState") is { } tunnel && tunnel != "unavailable" && tunnel != "disconnected",
                Text(properties, "developerModeStatus") == "enabled",
                Text(connection, "transportType") == "wired"));
        }

        return devices;

        static JsonElement Section(JsonElement element, string name) =>
            element.TryGetProperty(name, out JsonElement section) && section.ValueKind == JsonValueKind.Object ? section : default;

        static string? Text(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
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
    /// severity - an error for <c>ERROR</c>, a warning for <c>WARN</c> - and its text after the level,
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

    /// <summary>
    /// A line <c>devicectl</c>'s launch writes as it follows the game on a device, as the Console
    /// says it: the game's own as <see cref="Line"/> says them; <c>devicectl</c>'s error as an error;
    /// what it says of its own progress, a tunnel acquired, the app launched and waited on, not said,
    /// as the editor says it is playing the game.
    /// </summary>
    public static (LogSeverity Severity, string Text)? DeviceLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        string plain = Colors().Replace(line, string.Empty).Trim();
        if (Progress().IsMatch(plain)
            || plain.StartsWith("Launched application with ", StringComparison.Ordinal)
            || plain.StartsWith("Waiting for the application to terminate", StringComparison.Ordinal))
        {
            return null;
        }

        return plain.StartsWith("ERROR: ", StringComparison.Ordinal) ? (LogSeverity.Error, plain["ERROR: ".Length..]) : Line(line);
    }

    [GeneratedRegex(@"^\d{2}:\d{2}:\d{2}\s{2}")]
    private static partial Regex Progress();

    [GeneratedRegex(@"\x1b\[[0-9;]*m")]
    private static partial Regex Colors();

    [GeneratedRegex(@"^\S+Z\s+(?<level>ERROR|WARN|INFO|DEBUG|TRACE)\s+(?<text>.*)$")]
    private static partial Regex Leveled();

    /// <summary>
    /// What <c>open</c> is given to show a simulated device on this Mac's screen: Xcode's Simulator,
    /// on the device <paramref name="udid"/>, which Xcode keeps in its Developer folder up to Xcode 26;
    /// or Xcode 27's DeviceHub, which took its place among Xcode's own apps and shows the simulators
    /// started, and is given no device; null where this Xcode has neither.
    /// </summary>
    /// <param name="developer">Xcode's Developer folder.</param>
    /// <param name="udid">The simulated device the game is played on.</param>
    internal static string[]? SimulatorWindow(string developer, string udid)
    {
        string simulator = Path.Combine(developer, "Applications", "Simulator.app");
        if (Directory.Exists(simulator))
        {
            return ["-a", simulator, "--args", "-CurrentDeviceUDID", udid];
        }

        string hub = Path.GetFullPath(Path.Combine(developer, "..", "Applications", "DeviceHub.app"));
        return Directory.Exists(hub) ? ["-a", hub] : null;
    }

    /// <summary>The whole of Build And Run in the Simulator, said in the Console as it goes.</summary>
    private static void Play(string developer, string app, string identifier, string name, IReadOnlyList<string> arguments, Action<string>? picked, CancellationToken stop)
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

            // A window on the device the game is played on, where this Xcode has an app to show one.
            if (SimulatorWindow(developer, simulator.Udid) is { } opening)
            {
                Ran("/usr/bin/open", opening, stop, developer);
            }

            picked?.Invoke(simulator.Name);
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
                SimulatorLaunch(simulator.Udid, identifier, output, errors, arguments),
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

    /// <summary>The whole of Build And Run on a device, said in the Console as it goes.</summary>
    private static void PlayOnDevice(IOSTools tools, string app, string identifier, string name, IReadOnlyList<string> arguments, Action<string>? picked, CancellationToken stop)
    {
        try
        {
            IReadOnlyList<IOSDevice> devices = Devices(tools);
            bool locked = false;
            if (!devices.Any(each => each.Connected) && devices.FirstOrDefault(each => each.Wired) is { } plugged)
            {
                // A device plugged in that devicectl does not reach - locked, or not asked anything
                // since it was - is asked something: that opens the way to it where it can, and
                // says where it is locked ("the device was still locked").
                (int asked, string output, string errors) = Ran(tools.Developer, ["devicectl", "device", "info", "details", "--device", plugged.Identifier], stop);
                locked = asked != 0 && (output + errors).Contains("locked", StringComparison.OrdinalIgnoreCase);
                devices = Devices(tools);
            }

            if (devices.FirstOrDefault(device => device.Connected) is not { } device)
            {
                Log.Write(LogSeverity.Error, Source, NotReached(devices, locked));
                return;
            }

            if (!device.DeveloperMode)
            {
                Log.Write(LogSeverity.Error, Source, $"{device.Name} starts no app a developer signed until its Developer Mode is on: Settings > Privacy & Security > Developer Mode, then restart it and Build And Run again");
                return;
            }

            picked?.Invoke(device.Name);
            Log.Write(LogSeverity.Info, Source, $"installing {Path.GetFileName(app)} on {device.Name}");
            (int installed, string installOutput, string installErrors) = Ran(tools.Developer, ["devicectl", "device", "install", "app", "--device", device.Identifier, app], stop);
            if (installed != 0)
            {
                Log.Write(LogSeverity.Error, Source, $"{name} could not be installed on {device.Name}: {Said(installErrors, installOutput)}");
                return;
            }

            Log.Write(LogSeverity.Info, Source, $"playing {name} on {device.Name}");
            FollowConsole(tools.Developer, DeviceLaunch(device.Identifier, identifier, arguments), name, device.Name, stop);
        }
        catch (Exception failed) when (failed is IOException or Win32Exception or InvalidOperationException)
        {
            Log.Write(LogSeverity.Error, Source, $"{name} could not be run on the device: {failed.Message}");
        }
        catch (OperationCanceledException)
        {
            // The next Build And Run, or the editor closing.
        }
    }

    /// <summary>
    /// What Build And Run says where it reaches none of the <paramref name="devices"/>: the one
    /// plugged in by name, <paramref name="locked"/> or not, before any this Mac knew elsewhere.
    /// </summary>
    internal static string NotReached(IReadOnlyList<IOSDevice> devices, bool locked)
    {
        if (devices.FirstOrDefault(each => each.Wired) is { } plugged)
        {
            return locked
                ? $"{plugged.Name} is locked: unlock it, then Build And Run again"
                : $"{plugged.Name} is plugged in but not reached: unlock it and trust this Mac, then Build And Run again";
        }

        return devices.Count == 0
            ? "no iPhone or iPad is plugged in to install the game on: plug one in by USB, unlock it and trust this Mac, then Build And Run again"
            : $"{devices[0].Name} is not reached: plug it in by USB and unlock it, then Build And Run again";
    }

    /// <summary>
    /// What <c>xcrun</c> is told to start the game <paramref name="identifier"/> on the simulated
    /// <paramref name="simulator"/> with: its outputs to the two files, its command line after it,
    /// which the Simulator hands the game.
    /// </summary>
    internal static string[] SimulatorLaunch(string simulator, string identifier, string output, string errors, IReadOnlyList<string> arguments) =>
        ["simctl", "launch", "--terminate-running-process", $"--stdout={output}", $"--stderr={errors}", simulator, identifier, .. arguments];

    /// <summary>
    /// What <c>xcrun</c> is told to start the game <paramref name="identifier"/> on the
    /// <paramref name="device"/> with: its console followed, its command line after it, which
    /// <c>devicectl</c> hands the game.
    /// </summary>
    internal static string[] DeviceLaunch(string device, string identifier, IReadOnlyList<string> arguments) =>
        ["devicectl", "device", "process", "launch", "--console", "--terminate-existing", "--device", device, identifier, .. arguments];

    /// <summary>What a tool said went wrong, its lines in one, its errors first.</summary>
    private static string Said(string errors, string output) =>
        string.Join(" ", (errors + "\n" + output).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// How <c>devicectl</c>'s launch with the game's console is started, with the Xcode named: its
    /// outputs read, and an input of its own, which <c>--console</c> hands the game. Given the
    /// editor's, it starts nothing where that is closed, or a socket with nothing at its other end,
    /// as from a shell that is gone: error 10002, "Bad file descriptor" or "Invalid argument". It
    /// is given an empty one, which ends at once.
    /// </summary>
    internal static ProcessStartInfo ConsoleStart(string developer, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo("/usr/bin/xcrun")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["DEVELOPER_DIR"] = developer;
        return start;
    }

    /// <summary>
    /// Runs <c>devicectl</c>'s launch with the game's console, saying each line it writes in the
    /// Console until the game ends, or it is told to stop: then <c>devicectl</c> is killed rather
    /// than asked to end, as a signal it is sent it hands the game, which goes on playing.
    /// </summary>
    private static void FollowConsole(string developer, string[] arguments, string name, string device, CancellationToken stop)
    {
        using Process launch = Process.Start(ConsoleStart(developer, arguments)) ?? throw new IOException("devicectl could not be started");
        launch.StandardInput.Close();
        using CancellationTokenRegistration stopping = stop.Register(() => ToolProcess.End(launch));
        // Both outputs are read at once, standard error's on a thread of the process's own.
        var console = new DeviceConsole(name, device);
        var gate = new Lock();
        void Take(string? text)
        {
            if (text is not { Length: > 0 })
            {
                return;
            }

            lock (gate)
            {
                foreach ((LogSeverity severity, string said) in console.Take(text))
                {
                    Log.Write(severity, Source, said);
                }
            }
        }

        launch.ErrorDataReceived += (_, line) => Take(line.Data);
        launch.BeginErrorReadLine();
        while (launch.StandardOutput.ReadLine() is { } line)
        {
            Take(line);
        }

        launch.WaitForExit();
        if (!stop.IsCancellationRequested)
        {
            lock (gate)
            {
                (LogSeverity severity, string said) = console.End();
                Log.Write(severity, Source, said);
            }
        }
    }

    /// <summary>
    /// What <c>devicectl</c>'s launch writes, as the Console says it: before it says the game was
    /// launched, kept back, as it is its own; once it has, the game's lines as
    /// <see cref="DeviceLine"/> says them, those kept back first; at its end, that the game ended,
    /// or why it could not be started, plainly, a locked device as one.
    /// </summary>
    /// <param name="name">What the game is called.</param>
    /// <param name="device">The device's name.</param>
    public sealed class DeviceConsole(string name, string device)
    {
        private const string Launched = "Launched application with ";
        private const string Reason = "NSLocalizedFailureReason = ";
        private readonly List<string> _before = [];
        private bool _launched;

        /// <summary>The lines to say for a line <c>devicectl</c> wrote; none while it is kept back.</summary>
        public IReadOnlyList<(LogSeverity Severity, string Text)> Take(string line)
        {
            ArgumentNullException.ThrowIfNull(line);
            if (_launched)
            {
                return DeviceLine(line) is { } said ? [said] : [];
            }

            // The game's first lines can come on one output before the other says it launched.
            if (Colors().Replace(line, string.Empty).Trim().StartsWith(Launched, StringComparison.Ordinal))
            {
                _launched = true;
                return [.. _before.Select(DeviceLine).OfType<(LogSeverity, string)>()];
            }

            _before.Add(line);
            return [];
        }

        /// <summary>What to say as <c>devicectl</c> ends: that the game ended, or why it was not started.</summary>
        public (LogSeverity Severity, string Text) End()
        {
            if (_launched)
            {
                return (LogSeverity.Info, $"{name} ended on {device}");
            }

            string[] said = [.. _before.Select(line => Colors().Replace(line, string.Empty).Trim())];
            if (said.Any(line => line == "BSErrorCodeDescription = Locked"))
            {
                return (LogSeverity.Error, $"{name} could not be started, as {device} is locked: unlock it, then Build And Run again");
            }

            // The innermost reason, the last, is the plainest of Apple's errors nested in each other.
            string? why = said.Where(line => line.StartsWith(Reason, StringComparison.Ordinal)).Select(line => line[Reason.Length..]).LastOrDefault()
                ?? Innermost(said)
                ?? said.Where(line => line.StartsWith("ERROR: ", StringComparison.Ordinal)).Select(line => line["ERROR: ".Length..]).FirstOrDefault();
            return (LogSeverity.Error, $"{name} could not be started on {device}: {why ?? "devicectl said nothing of why"}");
        }

        /// <summary>
        /// The innermost of the errors <c>devicectl</c> wrote nested in each other, each after a line
        /// of dashes, by its first line, which describes it; null where it wrote none nested.
        /// </summary>
        private static string? Innermost(string[] said)
        {
            int last = Array.FindLastIndex(said, line => line.Length > 0 && line.All(sign => sign == '-'));
            return last >= 0 && last + 1 < said.Length ? said[last + 1] : null;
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
        (int ExitCode, string Output, string Errors) ran = IOSSigning.Run(tool, arguments, developer, stop);
        stop.ThrowIfCancellationRequested();
        return ran;
    }
}
