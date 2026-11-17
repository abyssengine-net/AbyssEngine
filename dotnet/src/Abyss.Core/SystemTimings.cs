namespace Abyss.Core;

/// <summary>
/// What a profiler is told of each system's run while it is a schedule's <see cref="Schedule.Timings"/>:
/// told after every run, on the thread that ran the system — a schedule run in parallel calls it
/// from several at once.
/// </summary>
public interface ISystemTimings
{
    /// <summary>Told after a system ran.</summary>
    /// <param name="timing">The run.</param>
    void Ran(in SystemTiming timing);
}

/// <summary>A system's run, as a profiler is told it; see <see cref="ISystemTimings"/>.</summary>
/// <param name="System">Its name; <see cref="SystemTiming.CommandsApplied"/> for the systems' commands, applied after they all ran.</param>
/// <param name="Plugin">The plugin that added it, or null for one no plugin did, and for the commands.</param>
/// <param name="Fixed">Whether it ran in a fixed step.</param>
/// <param name="Ticks">How long it took, in <see cref="System.Diagnostics.Stopwatch"/> ticks: its query and resources taken and given back with it.</param>
/// <param name="Allocated">How many bytes of C#'s heap it allocated, on its thread.</param>
public readonly record struct SystemTiming(string System, Type? Plugin, bool Fixed, long Ticks, long Allocated)
{
    /// <summary>What the systems' commands are called, applied after they all ran.</summary>
    public const string CommandsApplied = "Commands applied";
}
