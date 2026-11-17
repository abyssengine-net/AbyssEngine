using System.ComponentModel;
using System.Diagnostics;
using Abyss.Core;

namespace Abyss.Editor.ViewModels;

/// <summary>A device adb sees: its serial, what it is, as <c>adb devices -l</c> says, and whether it can be used.</summary>
/// <param name="Serial">What adb names it by: <c>RZGYC0SVS4V</c>.</param>
/// <param name="Model">What it is, its spaces as adb writes them made spaces again: <c>SM S166V</c>; its serial where adb does not say.</param>
/// <param name="State">What adb says of it: <c>device</c> for one to use, <c>unauthorized</c> for one that has not allowed this computer, <c>offline</c>.</param>
public sealed record AndroidDevice(string Serial, string Model, string State)
{
    /// <summary>Whether a game can be installed on it and started.</summary>
    public bool Ready => State == "device";
}

/// <summary>
/// Build And Run for Android: the APK installed on the phone plugged in, the game started on it, and
/// what it logs said in the Console as it plays, until it ends or the next Build And Run.
/// </summary>
/// <remarks>
/// <para>
/// <b>With adb</b>, the SDK's: the first device ready of those it sees, <c>adb install -r</c> to
/// replace the game that is there keeping its data, then the game stopped and started again, its
/// activity the engine's, <c>net.abyssengine.AbyssActivity</c>.
/// </para>
/// <para>
/// <b>Its log</b> is <c>adb logcat</c> of the game's process alone: everything it says under
/// <see cref="Tag"/> — the engine's log, its console, .NET's errors — and how it crashed, where it
/// does: Java's exception (<c>AndroidRuntime</c>), or the signal that ended it (<c>libc</c>'s
/// fatal lines). Not every other error in the process: a phone's drivers say dozens of their own
/// as a game starts. Each line in the Console as <see cref="Source"/>, an error and a warning as
/// the log says them.
/// </para>
/// <para>
/// Off the interface thread, from start to end; the Console takes a line from any thread.
/// </para>
/// </remarks>
public sealed class AndroidRunner : IDisposable
{
    /// <summary>What the Console says the game's lines come from.</summary>
    public const string Source = "android";

    /// <summary>The tag the engine logs everything a game says under, as <c>abyss_core::logcat</c> does.</summary>
    public const string Tag = "abyss";

    /// <summary>The activity a game's APK starts at, the engine's.</summary>
    public const string Activity = "net.abyssengine.AbyssActivity";

    private readonly Lock _lock = new();
    private CancellationTokenSource? _playing;

    /// <summary>
    /// Installs <paramref name="apk"/> on the phone plugged in and starts it, its log said in the
    /// Console as it plays; the game an earlier call started stops being followed.
    /// </summary>
    /// <param name="tools">Where adb is.</param>
    /// <param name="apk">The APK, its whole path.</param>
    /// <param name="package">Its package name, which Android starts it by.</param>
    /// <param name="name">What the game is called, as the Console says it.</param>
    public void Run(AndroidTools tools, string apk, string package, string name)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentException.ThrowIfNullOrEmpty(apk);
        ArgumentException.ThrowIfNullOrEmpty(package);

        CancellationToken stop;
        lock (_lock)
        {
            _playing?.Cancel();
            _playing?.Dispose();
            _playing = new CancellationTokenSource();
            stop = _playing.Token;
        }

        _ = Task.Run(() => Play(tools.Adb, apk, package, name, stop), stop);
    }

    /// <summary>Stops following the game started last; the game goes on playing on the phone.</summary>
    public void Stop()
    {
        lock (_lock)
        {
            _playing?.Cancel();
        }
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
    /// The devices <c>adb devices -l</c> says it sees, in its order: a line each after its heading,
    /// a serial, a state and what it says of the device, <c>model:SM_S166V</c> among it.
    /// </summary>
    public static IReadOnlyList<AndroidDevice> Devices(string said)
    {
        ArgumentNullException.ThrowIfNull(said);

        var devices = new List<AndroidDevice>();
        foreach (string line in said.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("List of devices", StringComparison.Ordinal) || line.StartsWith('*'))
            {
                continue;
            }

            string[] fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2)
            {
                continue;
            }

            string model = fields.Skip(2).FirstOrDefault(field => field.StartsWith("model:", StringComparison.Ordinal)) is { } named
                ? named["model:".Length..].Replace('_', ' ')
                : fields[0];
            devices.Add(new AndroidDevice(fields[0], model, fields[1]));
        }

        return devices;
    }

    /// <summary>
    /// A line of <c>adb logcat -v tag</c> as the Console says it: its priority made a severity — an
    /// error for <c>E</c>, <c>F</c> and <c>A</c>, a warning for <c>W</c> — and its text, the tag
    /// before it where it is not the engine's; null for a line that is none.
    /// </summary>
    public static (LogSeverity Severity, string Text)? Line(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        // "I/abyss: game: started", "E/libc: Fatal signal 11", the tag padded to a width at times.
        int colon = line.IndexOf(": ", StringComparison.Ordinal);
        if (line.Length < 3 || line[1] != '/' || colon < 0)
        {
            return null;
        }

        LogSeverity severity = line[0] switch
        {
            'E' or 'F' or 'A' => LogSeverity.Error,
            'W' => LogSeverity.Warning,
            _ => LogSeverity.Info,
        };
        string tag = line[2..colon].Trim();
        string text = line[(colon + 2)..];
        return (severity, tag == Tag ? text : $"{tag}: {text}");
    }

    /// <summary>The whole of Build And Run on the phone, said in the Console as it goes.</summary>
    private static void Play(string adb, string apk, string package, string name, CancellationToken stop)
    {
        try
        {
            // The server started first and on its own, so that no command it would start under
            // holds that command's output open as long as the server runs.
            Started(adb, ["start-server"]);

            IReadOnlyList<AndroidDevice> devices = Devices(Ran(adb, ["devices", "-l"], stop).Output);
            if (devices.FirstOrDefault(device => device.Ready) is not { } device)
            {
                Log.Write(LogSeverity.Error, Source, devices.FirstOrDefault(each => each.State == "unauthorized") is { } asking
                    ? $"{asking.Model} has not allowed this computer to debug it: unlock it and answer Allow USB debugging, then Build And Run again"
                    : "no Android device is plugged in to install the game on: plug one in by USB with USB debugging on, in its Developer options, then Build And Run again");
                return;
            }

            Log.Write(LogSeverity.Info, Source, $"installing {Path.GetFileName(apk)} on {device.Model}");
            string[] on = ["-s", device.Serial];
            (int installed, string output, string errors) = Ran(adb, [.. on, "install", "-r", apk], stop);
            if (installed != 0 || output.Contains("Failure", StringComparison.Ordinal))
            {
                string why = string.Join(" ", (errors + "\n" + output).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Where(line => !line.StartsWith("Performing", StringComparison.Ordinal)));
                Log.Write(LogSeverity.Error, Source, why.Contains("INSTALL_FAILED_UPDATE_INCOMPATIBLE", StringComparison.Ordinal)
                    ? $"{name} could not be installed on {device.Model}, as the {package} there was signed with another key, another computer's or a release key: uninstall it from the phone, then Build And Run again ({why})"
                    : why.Contains("INSTALL_FAILED_VERSION_DOWNGRADE", StringComparison.Ordinal)
                    ? $"{name} could not be installed on {device.Model}, as the {package} there has a larger version code: raise the Version or the Version Code in Project Settings > Player, or uninstall it from the phone ({why})"
                    : $"{name} could not be installed on {device.Model}: {why}");
                return;
            }

            Ran(adb, [.. on, "shell", "am", "force-stop", package], stop);
            (int started, string startOutput, string startErrors) = Ran(adb, [.. on, "shell", "am", "start", "-n", $"{package}/{Activity}"], stop);
            if (started != 0 || startOutput.Contains("Error", StringComparison.Ordinal))
            {
                Log.Write(LogSeverity.Error, Source, $"{name} was installed on {device.Model} but could not be started: {(startErrors + " " + startOutput).Trim()}");
                return;
            }

            string? pid = null;
            for (int tries = 0; tries < 40 && pid is null && !stop.IsCancellationRequested; tries++)
            {
                pid = Ran(adb, [.. on, "shell", "pidof", package], stop).Output.Trim() is { Length: > 0 } found ? found.Split(' ')[0] : null;
                if (pid is null)
                {
                    stop.WaitHandle.WaitOne(250);
                }
            }

            if (pid is null)
            {
                Log.Write(LogSeverity.Error, Source, $"{name} was started on {device.Model} and ended at once; see what the phone's log says of {package}");
                return;
            }

            Log.Write(LogSeverity.Info, Source, $"playing {name} on {device.Model}");
            Follow(adb, on, pid, package, name, device.Model, stop);
        }
        catch (Exception failed) when (failed is IOException or Win32Exception or InvalidOperationException)
        {
            Log.Write(LogSeverity.Error, Source, $"{name} could not be run on the phone: {failed.Message}");
        }
        catch (OperationCanceledException)
        {
            // The next Build And Run, or the editor closing.
        }
    }

    /// <summary>Says the game's log in the Console until its process ends, or it is told to stop.</summary>
    private static void Follow(string adb, string[] on, string pid, string package, string name, string model, CancellationToken stop)
    {
        using Process logcat = Process.Start(Start(adb, [.. on, "logcat", "-v", "tag", $"--pid={pid}", $"{Tag}:V", "AndroidRuntime:E", "libc:F", "*:S"]))
            ?? throw new IOException("adb logcat could not be started");
        using CancellationTokenRegistration stopping = stop.Register(() => End(logcat));
        logcat.ErrorDataReceived += (_, _) => { };
        logcat.BeginErrorReadLine();

        // Its process watched as its lines come, so that the log is let go of once the game ends.
        var watching = Task.Run(
            () =>
            {
                while (!stop.IsCancellationRequested && !logcat.HasExited)
                {
                    stop.WaitHandle.WaitOne(2000);
                    if (!stop.IsCancellationRequested && Ran(adb, [.. on, "shell", "pidof", package], CancellationToken.None).Output.Trim().Split(' ').All(each => each != pid))
                    {
                        Log.Write(LogSeverity.Info, Source, $"{name} ended on {model}");
                        End(logcat);
                        return;
                    }
                }
            },
            CancellationToken.None);

        while (logcat.StandardOutput.ReadLine() is { } line)
        {
            if (Line(line) is { } said)
            {
                Log.Write(said.Severity, Source, said.Text);
            }
        }

        watching.Wait(TimeSpan.FromSeconds(5));
    }

    /// <summary>Ends a process, where it has not ended on its own first.</summary>
    private static void End(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception gone) when (gone is InvalidOperationException or Win32Exception)
        {
            // It ended on its own.
        }
    }

    /// <summary>Runs adb to its end, both its outputs read; ended where it is told to stop.</summary>
    private static (int ExitCode, string Output, string Errors) Ran(string adb, string[] arguments, CancellationToken stop)
    {
        using Process process = Process.Start(Start(adb, arguments)) ?? throw new IOException($"adb could not be started at {adb}");
        using CancellationTokenRegistration stopping = stop.Register(() => End(process));
        Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        stop.ThrowIfCancellationRequested();
        return (process.ExitCode, output, errors.Result);
    }

    /// <summary>Runs adb to its end with nothing of its output read: what starts its server, which goes on after it.</summary>
    private static void Started(string adb, string[] arguments)
    {
        ProcessStartInfo start = Start(adb, arguments);
        start.RedirectStandardOutput = false;
        start.RedirectStandardError = false;
        using Process process = Process.Start(start) ?? throw new IOException($"adb could not be started at {adb}");
        process.WaitForExit();
    }

    /// <summary>How adb is started, with its arguments, its outputs read and no window of its own.</summary>
    private static ProcessStartInfo Start(string adb, string[] arguments)
    {
        var start = new ProcessStartInfo(adb)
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

        return start;
    }
}
