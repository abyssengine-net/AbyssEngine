using Abyss.Native;

namespace Abyss.Core;

/// <summary>Identifies a system registered with a <see cref="World"/>.</summary>
/// <param name="Value">The native system id.</param>
/// <remarks>
/// Ids are assigned in registration order and are <b>not</b> stable across
/// <see cref="World.ClearSystems"/>, because hot reload replaces whole assemblies worth of systems
/// at once and the registry is rebuilt rather than edited.
/// </remarks>
[ProcessLocal]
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
    /// False when the failure happened while resolving the query - a borrow conflict, say. That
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

public sealed unsafe partial class World
{
    /// <summary>
    /// Declares a system by the access it will take, validated as a query's would be, so a shape a query
    /// would reject is refused here rather than mid-frame.
    /// </summary>
    /// <param name="name">Display name, used in conflict diagnostics.</param>
    /// <param name="terms">The components the system reads and writes.</param>
    /// <param name="filters">Presence constraints narrowing which entities it applies to.</param>
    /// <param name="resources">The resources the system reads and writes.</param>
    public SystemId RegisterSystem(
        string name,
        ReadOnlySpan<QueryTerm> terms,
        ReadOnlySpan<QueryFilter> filters = default,
        ReadOnlySpan<ResourceTerm> resources = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // A system touching only resources is legitimate - a clock advancing, say - but one
        // touching neither components nor resources does nothing at all.
        if (terms.IsEmpty && resources.IsEmpty)
        {
            throw new ArgumentException(
                "A system must declare at least one component or resource.",
                nameof(terms));
        }

        Span<NativeQueryTerm> nativeTerms = terms.Length <= 16
            ? stackalloc NativeQueryTerm[terms.Length]
            : new NativeQueryTerm[terms.Length];

        for (int i = 0; i < terms.Length; i++)
        {
            nativeTerms[i] = terms[i].ToNative();
        }

        Span<NativeQueryFilter> nativeFilters = filters.Length <= 16
            ? stackalloc NativeQueryFilter[filters.Length]
            : new NativeQueryFilter[filters.Length];

        for (int i = 0; i < filters.Length; i++)
        {
            nativeFilters[i] = filters[i].ToNative();
        }

        Span<NativeResourceTerm> nativeResources = resources.Length <= 16
            ? stackalloc NativeResourceTerm[resources.Length]
            : new NativeResourceTerm[resources.Length];

        for (int i = 0; i < resources.Length; i++)
        {
            nativeResources[i] = resources[i].ToNative();
        }

        uint id;
        fixed (NativeQueryTerm* t = nativeTerms)
        fixed (NativeQueryFilter* f = nativeFilters)
        fixed (NativeResourceTerm* r = nativeResources)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_system_register(
                    _handle,
                    name,
                    t,
                    (uint)terms.Length,
                    f,
                    (uint)filters.Length,
                    r,
                    (uint)resources.Length,
                    &id));
        }

        return new SystemId(id);
    }

    /// <summary>Removes every registered system. Ids are not stable across this call.</summary>
    public void ClearSystems()
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_clear(_handle));
    }

    /// <summary>
    /// Removes every system registered after the first <paramref name="count"/>, keeping those with their ids:
    /// what Stop does, the game's going and the engine's and what always runs staying. Take the count from
    /// <see cref="SystemCount"/> before registering what is to go.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    public void ClearSystemsAfter(int count)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_clear_after(_handle, (uint)count));
    }

    /// <summary>Whether two systems may be in flight at the same time.</summary>
    public bool AreCompatible(SystemId first, SystemId second)
    {
        ThrowIfDisposed();
        uint compatible;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_system_compatible(_handle, first.Value, second.Value, &compatible));
        return compatible != 0;
    }

    /// <summary>
    /// Computes the conflict graph over every registered system: systems no conflict joins may run
    /// concurrently. Allocates; for when the schedule is built, not every frame.
    /// </summary>
    public IReadOnlyList<SystemConflict> ComputeSystemConflicts()
    {
        ThrowIfDisposed();

        NativeSystemConflict* conflicts;
        uint count;

        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_schedule_conflicts(_handle, &conflicts, &count));

        if (count == 0)
        {
            return [];
        }

        var result = new SystemConflict[count];
        for (uint i = 0; i < count; i++)
        {
            ref readonly NativeSystemConflict native = ref conflicts[i];

            var components = new ComponentId[native.ComponentCount];
            for (uint c = 0; c < native.ComponentCount; c++)
            {
                components[c] = new ComponentId(native.Components[c]);
            }

            result[i] = new SystemConflict(
                new SystemId(native.FirstSystem),
                new SystemId(native.SecondSystem),
                components,
                native.Total != 0);
        }

        return result;
    }
}
