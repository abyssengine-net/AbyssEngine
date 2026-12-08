using Abyss.Native;

namespace Abyss.Core;

/// <summary>An untyped component id, as the native core knows it.</summary>
/// <param name="Value">The Bevy component id.</param>
[ProcessLocal]
public readonly record struct ComponentId(uint Value);

/// <summary>
/// A component type registered with a <see cref="World"/>, carrying the CLR type it maps to.
/// </summary>
/// <remarks>
/// The type parameter is what lets <see cref="Chunk.GetSpan{T}"/> hand back a typed span without
/// the caller restating the element type, and what lets the query validate that a column really
/// does hold <typeparamref name="T"/>-sized elements.
/// </remarks>
/// <typeparam name="T">The plain-data struct this component stores.</typeparam>
public readonly struct ComponentType<T>
    where T : unmanaged
{
    internal ComponentType(uint id) => Id = new ComponentId(id);

    /// <summary>The native component id.</summary>
    public ComponentId Id { get; }

    /// <summary>Size of one element in bytes.</summary>
    public static unsafe int Size => sizeof(T);

    /// <summary>A query term that reads this component.</summary>
    public QueryTerm Read() => new(Id, ComponentAccess.Read, Size);

    /// <summary>A query term that reads and writes this component.</summary>
    public QueryTerm Write() => new(Id, ComponentAccess.Write, Size);

    /// <summary>A filter requiring entities to have this component, without selecting it.</summary>
    public QueryFilter With() => new(Id, FilterKind.With);

    /// <summary>A filter requiring entities not to have this component.</summary>
    public QueryFilter Without() => new(Id, FilterKind.Without);

    /// <summary>Allows a typed component to be used wherever an untyped id is expected.</summary>
    public static implicit operator ComponentId(ComponentType<T> type) => type.Id;
}

/// <summary>
/// A presence constraint that narrows which entities a query matches, without producing a column.
/// </summary>
/// <remarks>
/// Two systems writing <c>Position</c> over provably disjoint entities do not conflict, but the
/// conflict analysis proves it only from <c>With</c>/<c>Without</c>; without filters every writer
/// conflicts with every other.
/// </remarks>
public readonly struct QueryFilter
{
    internal QueryFilter(ComponentId component, FilterKind kind)
    {
        Component = component;
        Kind = kind;
    }

    /// <summary>The component being constrained.</summary>
    public ComponentId Component { get; }

    /// <summary>Whether the component must be present or absent.</summary>
    public FilterKind Kind { get; }

    internal NativeQueryFilter ToNative() => new()
    {
        ComponentId = Component.Value,
        Kind = (uint)Kind,
    };
}

/// <summary>One component a query touches, and how.</summary>
public readonly struct QueryTerm
{
    internal QueryTerm(ComponentId component, ComponentAccess access, int elementSize)
    {
        Component = component;
        Access = access;
        ElementSize = elementSize;
    }

    /// <summary>The component this term selects.</summary>
    public ComponentId Component { get; }

    /// <summary>Whether the system intends to write to it.</summary>
    public ComponentAccess Access { get; }

    /// <summary>
    /// Size of one element in bytes, recorded so that <see cref="Chunk.GetSpan{T}"/> can reject a
    /// column being read as the wrong type.
    /// </summary>
    internal int ElementSize { get; }

    internal NativeQueryTerm ToNative() => new()
    {
        ComponentId = Component.Value,
        Access = (uint)Access,
    };
}
