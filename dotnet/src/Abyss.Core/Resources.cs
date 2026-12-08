using Abyss.Native;

namespace Abyss.Core;

/// <summary>An untyped resource id, as the native core knows it.</summary>
/// <param name="Value">The Bevy component id backing the resource.</param>
[ProcessLocal]
public readonly record struct ResourceId(uint Value);

/// <summary>
/// A resource type registered with a <see cref="World"/> - singleton data with no entity attached.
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

public sealed unsafe partial class World
{
    /// <summary>
    /// Registers <typeparamref name="T"/> as a resource type, singleton data with no entity, plain data as a
    /// component is; <see cref="InsertResource{T}"/> gives it a value.
    /// </summary>
    /// <remarks>
    /// Once a type and a name: registering again gives back the same resource, so a plugin built at every Play
    /// keeps one, as Bevy never takes an id back (bevy_ecs 0.20.1, <c>src/component/register.rs:285</c>). A
    /// game's scripts built again are other types, so a resource whose fields changed is new.
    /// </remarks>
    /// <param name="name">What it is called; defaults to the type's name.</param>
    public ResourceType<T> RegisterResource<T>(string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();

        string called = name ?? typeof(T).Name;
        if (_resources.TryGetValue((typeof(T), called), out uint known))
        {
            return new ResourceType<T>(known);
        }

        uint id;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_register(
                _handle,
                called,
                (uint)sizeof(T),
                (uint)AlignmentOf<T>(),
                &id));

        _resources[(typeof(T), called)] = id;
        return new ResourceType<T>(id);
    }

    /// <summary>The resource <typeparamref name="T"/> was registered as under a name; see <see cref="RegisterResource{T}"/>.</summary>
    /// <param name="name">What it was called; defaults to the type's name.</param>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is not registered as a resource under that name in this world.</exception>
    public ResourceType<T> Resource<T>(string? name = null)
        where T : unmanaged
    {
        ThrowIfDisposed();

        return _resources.TryGetValue((typeof(T), name ?? typeof(T).Name), out uint id)
            ? new ResourceType<T>(id)
            : throw new InvalidOperationException(
                $"{typeof(T).Name} is not registered as a resource in this world: register it before anything " +
                $"asks for it, with RegisterResource<{typeof(T).Name}>().");
    }

    /// <summary>
    /// Gives the resource a zero-initialized value, replacing any existing one. The first insertion spawns the
    /// entity holding it, so outstanding chunks are stale.
    /// </summary>
    public void InsertResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_insert(_handle, resource.Id.Value));

        RefreshVersion();
    }

    /// <summary>Removes the resource's value. Returns whether there was one.</summary>
    public bool RemoveResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_remove(_handle, resource.Id.Value, &removed));

        RefreshVersion();
        return removed != 0;
    }

    /// <summary>
    /// Takes away the resource's value and the entity it was held on, which a removal keeps for the
    /// next value: what a registration nothing will give a value again is let go of with, as the code
    /// that registered it is.
    /// </summary>
    private void ForgetResource(uint resource)
    {
        uint removed;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_forget(_handle, resource, &removed));

        RefreshVersion();
    }

    /// <summary>Whether the resource currently holds a value.</summary>
    public bool HasResource<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint present;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_has(_handle, resource.Id.Value, &present));

        return present != 0;
    }

    /// <summary>
    /// Reads and writes a resource outside a system, in place in native memory, valid until the world changes
    /// shape. A system declares its resources and takes <see cref="Res{T}"/>/<see cref="ResMut{T}"/> instead.
    /// </summary>
    /// <remarks>
    /// With <see cref="BorrowChecking"/> on, the borrow is checked at the call only, as a <c>ref T</c> outlives
    /// any scope: use <see cref="BorrowResource{T}"/> where the borrow must last as long as the reference.
    /// </remarks>
    /// <exception cref="AbyssException">
    /// Borrow checking is on and something else holds the resource.
    /// </exception>
    public ref T ResourceValue<T>(ResourceType<T> resource)
        where T : unmanaged
    {
        byte* pointer = FetchResource(resource.Id);
        ReleaseResource(resource.Id);
        return ref *(T*)pointer;
    }

    /// <summary>
    /// Takes an exclusive borrow of a resource and holds it until the borrow is disposed, the counterpart of
    /// <c>using var chunks = query.Resolve();</c>. Prefer it to <see cref="ResourceValue{T}"/> where the
    /// reference is kept for more than one statement.
    /// </summary>
    /// <exception cref="AbyssException">
    /// Borrow checking is on and something else holds the resource.
    /// </exception>
    public ResourceBorrow<T> BorrowResource<T>(ResourceType<T> resource)
        where T : unmanaged
        => new(this, resource.Id, FetchResource(resource.Id));

    /// <summary>Fetches one resource exclusively, taking the borrow that implies.</summary>
    private byte* FetchResource(ResourceId resource)
    {
        ThrowIfDisposed();

        NativeResourceTerm term = ExclusiveTerm(resource);
        byte* pointer;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_pointers(_handle, &term, 1, &pointer));

        return pointer;
    }

    /// <summary>Gives back what <see cref="FetchResource"/> took.</summary>
    internal void ReleaseResource(ResourceId resource)
    {
        if (!_borrowChecking || _handle == 0)
        {
            return;
        }

        NativeResourceTerm term = ExclusiveTerm(resource);
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_resource_release(_handle, &term, 1));
    }

    private static NativeResourceTerm ExclusiveTerm(ResourceId resource)
        => new() { ResourceId = resource.Value, Access = (uint)ComponentAccess.Write };

    /// <summary>
    /// Fetches pointers for several resources in one crossing, taking their borrows, shared or exclusive by
    /// term. All or nothing: a missing resource leaves <paramref name="destination"/> untouched and takes none.
    /// </summary>
    internal void ResourcePointers(ReadOnlySpan<NativeResourceTerm> terms, Span<nint> destination)
    {
        if (terms.IsEmpty)
        {
            return;
        }

        fixed (NativeResourceTerm* termPointer = terms)
        fixed (nint* target = destination)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_resource_pointers(_handle, termPointer, (uint)terms.Length, (byte**)target));
        }
    }

    /// <summary>Releases the borrows <see cref="ResourcePointers"/> took; no crossing at all with borrow checking off.</summary>
    internal void ReleaseResources(ReadOnlySpan<NativeResourceTerm> terms)
    {
        if (terms.IsEmpty || !_borrowChecking || _handle == 0)
        {
            return;
        }

        fixed (NativeResourceTerm* termPointer = terms)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_resource_release(_handle, termPointer, (uint)terms.Length));
        }
    }
}
