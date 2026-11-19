using System.ComponentModel;
using System.Diagnostics;

namespace Abyss.Editor.ViewModels;

/// <summary>Runs a command-line tool a build or a device needs to its end, both its outputs read.</summary>
internal static class ToolProcess
{
    /// <summary>Runs <paramref name="tool"/> to its end, with no window, both its outputs read; it and all it started are ended where it is told to stop.</summary>
    /// <param name="tool">The tool, its whole path or a name the system finds.</param>
    /// <param name="arguments">Its arguments, each passed as one.</param>
    /// <param name="environment">Variables it is given beyond the editor's own; null for none.</param>
    /// <param name="stop">Ends it; what it wrote until then is returned.</param>
    /// <exception cref="IOException">It could not be started.</exception>
    public static (int ExitCode, string Output, string Errors) Run(
        string tool,
        IEnumerable<string> arguments,
        IReadOnlyDictionary<string, string>? environment = null,
        CancellationToken stop = default)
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

        if (environment is not null)
        {
            foreach ((string name, string value) in environment)
            {
                start.Environment[name] = value;
            }
        }

        try
        {
            using Process process = Process.Start(start) ?? throw new IOException($"{tool} could not be started");
            using CancellationTokenRegistration stopping = stop.Register(() => End(process));
            Task<string> errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output, errors.Result);
        }
        catch (Win32Exception missing)
        {
            throw new IOException($"{tool} could not be started: {missing.Message}", missing);
        }
    }

    /// <summary>Ends <paramref name="process"/> and all it started, where it has not ended on its own.</summary>
    public static void End(Process process)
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
}
