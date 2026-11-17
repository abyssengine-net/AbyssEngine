namespace Abyss.Core;

/// <summary>Identifies a system registered with a <see cref="World"/>.</summary>
/// <param name="Value">The native system id.</param>
/// <remarks>
/// Ids are assigned in registration order and are <b>not</b> stable across
/// <see cref="World.ClearSystems"/>, because hot reload replaces whole assemblies worth of systems
/// at once and the registry is rebuilt rather than edited.
/// </remarks>
public readonly record struct SystemId(uint Value);

/// <summary>A system that threw while the schedule was running it.</summary>
public sealed class SystemFailure
{
    internal SystemFailure(
        SystemId system,
        string name,
        Exception exception,
        long frame,
        int consecutiveFailures,
        bool executed)
    {
        System = system;
        Name = name;
        Exception = exception;
        Frame = frame;
        ConsecutiveFailures = consecutiveFailures;
        Executed = executed;
    }

    /// <summary>The system that failed.</summary>
    public SystemId System { get; }

    /// <summary>Its display name.</summary>
    public string Name { get; }

    /// <summary>What it threw.</summary>
    public Exception Exception { get; }

    /// <summary>The frame it failed on.</summary>
    public long Frame { get; }

    /// <summary>
    /// How many frames in a row this system has now failed, counting this one. Resets on success.
    /// </summary>
    public int ConsecutiveFailures { get; }

    /// <summary>
    /// Whether the system body actually ran.
    /// </summary>
    /// <remarks>
    /// False when the failure happened while resolving the query — a borrow conflict, say. That
    /// is an engine-level problem with the schedule rather than a bug in gameplay code, so a host
    /// may reasonably want to treat the two differently.
    /// </remarks>
    public bool Executed { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        string phase = Executed ? "threw" : "could not be resolved";
        string repeat = ConsecutiveFailures > 1
            ? $" ({ConsecutiveFailures} frames in a row)"
            : string.Empty;

        return $"system '{Name}' {phase} on frame {Frame}{repeat}: {Exception}";
    }
}

/// <summary>Called when a system fails. See <see cref="Schedule.SystemFailed"/>.</summary>
public delegate void SystemErrorHandler(SystemFailure failure);

/// <summary>
/// A pair of systems that cannot be in flight at the same time.
/// </summary>
/// <remarks>
/// A conflict is a scheduling constraint, not an error. Two systems that both write the same
/// component are perfectly valid; they simply have to be ordered rather than run concurrently.
/// What the engine refuses to do is let them overlap silently.
/// </remarks>
public sealed class SystemConflict
{
    internal SystemConflict(SystemId first, SystemId second, ComponentId[] components, bool total)
    {
        First = first;
        Second = second;
        Components = components;
        IsTotal = total;
    }

    /// <summary>The lower-numbered system.</summary>
    public SystemId First { get; }

    /// <summary>The higher-numbered system.</summary>
    public SystemId Second { get; }

    /// <summary>
    /// The components responsible. Empty when <see cref="IsTotal"/> is set.
    /// </summary>
    public IReadOnlyList<ComponentId> Components { get; }

    /// <summary>
    /// Whether the systems conflict on everything rather than on specific components, which
    /// happens when one of them declares access to the whole world.
    /// </summary>
    public bool IsTotal { get; }

    /// <inheritdoc/>
    public override string ToString()
    {
        string detail = IsTotal
            ? "all components"
            : string.Join(", ", Components.Select(c => c.Value));

        return $"system {First.Value} and system {Second.Value} conflict on {detail}";
    }
}
