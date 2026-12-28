using Abyss.Native;

namespace Abyss.Core;

/// <summary>One entity's component, read and written by its type: what a system reaches another entity with.</summary>
public sealed unsafe partial class World
{
    /// <summary>
    /// How many component types have been asked for by <see cref="TryRead{T}"/> or <see cref="Write{T}"/>
    /// in this process, each given the next place in every world's <see cref="_bound"/>.
    /// </summary>
    private static int s_typesAsked;

    /// <summary>Each type's id in this world plus one, at its <see cref="Slot{T}.Index"/>; zero where not asked yet.</summary>
    private uint[] _bound = [];

    /// <summary>
    /// Copies <paramref name="entity"/>'s component <typeparamref name="T"/> into <paramref name="value"/>, in
    /// one call into the engine: <c>false</c>, and the default, where the entity is gone or carries no
    /// <typeparamref name="T"/>, or is no entity at all, such as an empty <see cref="EntityRef"/>'s.
    /// </summary>
    /// <remarks>
    /// <code>
    /// if (world.TryRead(turret.Target.Entity, out GlobalTransform target))
    /// {
    ///     Vector3 toward = target.Translation.AsVector3() - here;
    /// }
    /// </code>
    /// </remarks>
    /// <typeparam name="T">A component declared from C#, or the engine's <see cref="Core.Transform"/> or <see cref="Core.GlobalTransform"/>.</typeparam>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no component of this world's.</exception>
    public bool TryRead<T>(ulong entity, out T value)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint component = IdOf<T>();
        T read = default;
        uint found;
        AbyssFfi.ThrowIfFailed(
            AbyssFfi.abyss_entity_component_get(_handle, entity, component, (byte*)&read, (uint)sizeof(T), &found));
        value = read;
        return found != 0;
    }

    /// <summary>
    /// Copies <paramref name="entity"/>'s <paramref name="component"/> into <paramref name="into"/>, which
    /// is at least its size, in one call into the engine that makes no garbage: <c>false</c>, and
    /// <paramref name="into"/> as it was, where the entity is gone or carries none.
    /// </summary>
    /// <exception cref="AbyssException">The component is no component of this world's, or bigger than <paramref name="into"/>.</exception>
    internal bool TryReadComponent(ulong entity, ComponentId component, Span<byte> into)
    {
        ThrowIfDisposed();

        uint found;
        fixed (byte* bytes = into)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_get(_handle, entity, component.Value, bytes, (uint)into.Length, &found));
        }

        return found != 0;
    }

    /// <summary>
    /// Writes <paramref name="value"/> as <paramref name="entity"/>'s component <typeparamref name="T"/>, at
    /// once, in one call into the engine, which systems after this one see as changed:
    /// <c>false</c>, and nothing written, where the entity is gone or carries no <typeparamref name="T"/>.
    /// </summary>
    /// <remarks>
    /// A component declared from C# is written whole. Of the engine's, a <see cref="Core.Transform"/> is
    /// written field by field; a <see cref="Core.GlobalTransform"/> is Bevy's to work out from transforms, so
    /// one written is replaced at the next frame.
    /// </remarks>
    /// <typeparam name="T">A component declared from C#, or the engine's <see cref="Core.Transform"/> or <see cref="Core.GlobalTransform"/>.</typeparam>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> is no component of this world's.</exception>
    public bool Write<T>(ulong entity, in T value)
        where T : unmanaged
    {
        ThrowIfDisposed();

        uint component = IdOf<T>();
        uint found;
        fixed (T* bytes = &value)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_entity_component_set(_handle, entity, component, (byte*)bytes, (uint)sizeof(T), &found));
        }

        return found != 0;
    }

    /// <summary>The id of the component <typeparamref name="T"/> is in this world, found once and kept.</summary>
    private uint IdOf<T>()
        where T : unmanaged
    {
        int slot = Slot<T>.Index;
        uint[] bound = _bound;
        if ((uint)slot < (uint)bound.Length && bound[slot] != 0)
        {
            return bound[slot] - 1;
        }

        uint id = typeof(T) == typeof(Transform) ? Transform().Id.Value
            : typeof(T) == typeof(GlobalTransform) ? GlobalTransform().Id.Value
            : Component<T>().Id.Value;

        // A new array each time, so a reader never sees one half written.
        uint[] grown = new uint[Math.Max(slot + 1, bound.Length)];
        bound.CopyTo(grown, 0);
        grown[slot] = id + 1;
        _bound = grown;
        return id;
    }

    /// <summary>A place for <typeparamref name="T"/> in every world's <see cref="_bound"/>, given it the first time it is asked for.</summary>
    private static class Slot<T>
    {
        /// <summary>Its place.</summary>
        public static readonly int Index = Interlocked.Increment(ref s_typesAsked) - 1;
    }
}
