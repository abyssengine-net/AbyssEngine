using Abyss.Native;

namespace Abyss.Core;

/// <summary>An untyped resource id, as the native core knows it.</summary>
/// <param name="Value">The Bevy component id backing the resource.</param>
public readonly record struct ResourceId(uint Value);

/// <summary>
/// A resource type registered with a <see cref="World"/> — singleton data with no entity attached.
/// </summary>
/// <remarks>
/// Registration and insertion are separate, mirroring components: a system can declare access to
/// a resource before anything has supplied a value, just as it can query a component no entity
/// has yet.
/// </remarks>
/// <typeparam name="T">The plain-data struct this resource stores.</typeparam>
public readonly struct ResourceType<T>
    where T : unmanaged
{
    internal ResourceType(uint id) => Id = new ResourceId(id);

    /// <summary>The native resource id.</summary>
    public ResourceId Id { get; }

    /// <summary>A term declaring read access to this resource.</summary>
    public ResourceTerm Read() => new(Id, ComponentAccess.Read);

    /// <summary>A term declaring read/write access to this resource.</summary>
    public ResourceTerm Write() => new(Id, ComponentAccess.Write);

    /// <summary>Allows a typed resource to be used wherever an untyped id is expected.</summary>
    public static implicit operator ResourceId(ResourceType<T> type) => type.Id;
}

/// <summary>One resource a system reads or writes.</summary>
public readonly struct ResourceTerm
{
    internal ResourceTerm(ResourceId resource, ComponentAccess access)
    {
        Resource = resource;
        Access = access;
    }

    /// <summary>The resource this term selects.</summary>
    public ResourceId Resource { get; }

    /// <summary>Whether the system intends to write to it.</summary>
    public ComponentAccess Access { get; }

    internal NativeResourceTerm ToNative() => new()
    {
        ResourceId = Resource.Value,
        Access = (uint)Access,
    };
}

/// <summary>
/// An exclusive borrow of a resource, held for as long as the borrow is alive.
/// </summary>
/// <remarks>
/// <para>
/// As <see cref="ChunkCollection"/>: a <c>ref struct</c> whose <see cref="Dispose"/> gives the borrow back,
/// used with <c>using</c>, which the compiler keeps out of fields and closures.
/// </para>
/// <para>
/// Always exclusive, as this path hands out a writable <c>ref</c>; a shared borrow is a system's
/// <see cref="Res{T}"/>, scoped by the schedule.
/// </para>
/// </remarks>
/// <typeparam name="T">The resource's struct type.</typeparam>
public readonly unsafe ref struct ResourceBorrow<T>
    where T : unmanaged
{
    private readonly World _world;
    private readonly ResourceId _resource;
    private readonly T* _value;

    internal ResourceBorrow(World world, ResourceId resource, byte* value)
    {
        _world = world;
        _resource = resource;
        _value = (T*)value;
    }

    /// <summary>The resource's value. Writing to it writes to the world.</summary>
    public ref T Value => ref *_value;

    /// <summary>Gives the borrow back.</summary>
    public void Dispose() => _world.ReleaseResource(_resource);
}

/// <summary>Read-only access to a resource's value, pointing at the native storage.</summary>
/// <remarks>
/// A <c>ref struct</c> for the same reason chunks are: the pointer is valid only for the system
/// run that produced it, and the compiler is the cheapest place to enforce that.
/// </remarks>
/// <typeparam name="T">The resource's struct type.</typeparam>
public readonly unsafe ref struct Res<T>
    where T : unmanaged
{
    private readonly T* _value;

    internal Res(byte* value) => _value = (T*)value;

    /// <summary>The resource's value. Reading goes straight to native memory; no copy is made.</summary>
    public ref readonly T Value => ref *_value;
}

/// <summary>Read/write access to a resource's value, pointing at the native storage.</summary>
/// <typeparam name="T">The resource's struct type.</typeparam>
public readonly unsafe ref struct ResMut<T>
    where T : unmanaged
{
    private readonly T* _value;

    internal ResMut(byte* value) => _value = (T*)value;

    /// <summary>The resource's value. Writing to it writes to the world.</summary>
    public ref T Value => ref *_value;
}
