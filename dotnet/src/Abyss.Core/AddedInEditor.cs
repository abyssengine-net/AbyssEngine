using System.Runtime.InteropServices;

namespace Abyss.Core;

/// <summary>
/// Fills a <typeparamref name="T"/> the editor has just put on <paramref name="entity"/>, from what
/// the entity is: a collider made the size of the sprite it is put on.
/// </summary>
/// <param name="world">The world, on the engine thread.</param>
/// <param name="entity">The entity it was put on.</param>
/// <param name="added">The component as it starts, its initializers' values, to change.</param>
public delegate void AddedInEditor<T>(World world, ulong entity, ref T added)
    where T : unmanaged;

/// <summary>
/// Changes a <typeparamref name="T"/> on <paramref name="entity"/>, whose sprite the editor has just
/// resized from <paramref name="from"/> to <paramref name="to"/>, in the entity's own units: a
/// collider kept fitted to the sprite as the Rect tool stretches it.
/// </summary>
/// <param name="world">The world, on the engine thread.</param>
/// <param name="entity">The entity whose sprite was resized.</param>
/// <param name="from">The size it was drawn at.</param>
/// <param name="to">The size it is drawn at now.</param>
/// <param name="component">The component, to change.</param>
public delegate void SpriteResizedInEditor<T>(World world, ulong entity, System.Numerics.Vector2 from, System.Numerics.Vector2 to, ref T component)
    where T : unmanaged;

/// <remarks>
/// What is done to a component the editor adds (<see cref="WhenAddedInEditor{T}"/>), and to one whose
/// entity's sprite the editor resizes (<see cref="WhenSpriteResizedInEditor{T}"/>).
/// </remarks>
public sealed partial class Schedule
{
    private readonly List<(ComponentId Component, Action<World, ulong> Fill)> _addedInEditor = [];
    private readonly List<(ComponentId Component, Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2> Follow)> _resizedInEditor = [];

    /// <summary>
    /// Has the editor change a <typeparamref name="T"/> on an entity as it resizes the entity's
    /// sprite — its Size changed by the Rect tool, typed in the Inspector, given back to the image's,
    /// or any of those undone — inside the same step of the undo: how a collider stays fitted to its
    /// sprite as the sprite is stretched. For an <see cref="EditorOnlyAttribute"/> plugin's
    /// <see cref="IPlugin.Build"/>; let go of with this schedule.
    /// </summary>
    /// <remarks>
    /// Told the size the sprite was drawn at and the size it is drawn at now, however it changed, so a
    /// drag told at every frame is followed a step at a time and an undo is the way back. One that
    /// throws is said in the logs, and the component left as it was.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule WhenSpriteResizedInEditor<T>(SpriteResizedInEditor<T> follow)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(follow);
        ComponentType<T> type = World.Component<T>();

        void Follow(World world, ulong entity, System.Numerics.Vector2 from, System.Numerics.Vector2 to)
        {
            int size = ComponentType<T>.Size;
            Span<byte> bytes = size <= 1024 ? stackalloc byte[size] : new byte[size];
            world.ReadComponent(entity, type.Id, bytes);
            T held = MemoryMarshal.Read<T>(bytes);
            follow(world, entity, from, to, ref held);
            MemoryMarshal.Write(bytes, in held);
            world.WriteComponent(entity, type.Id, 0, bytes);
        }

        _resizedInEditor.Add((type.Id, Follow));
        World.FollowsSpriteResize(type.Id, Follow);
        return this;
    }

    /// <summary>
    /// Has the editor fill a <typeparamref name="T"/> it puts on an entity with Add Component (after its
    /// initializers, within the same undo step) from what the entity is: a collider fitting the sprite it
    /// is put on. For an <see cref="EditorOnlyAttribute"/> plugin's <see cref="IPlugin.Build"/>: the component
    /// stays plain data, and what fits it is the plugin's.
    /// </summary>
    /// <remarks>
    /// Let go of with this schedule. A component loaded with a scene, spawned by code or added as a game
    /// plays is not filled: only what a person adds in the editor. One that throws is logged, and the
    /// component kept as it started.
    /// </remarks>
    /// <returns>This schedule, for chaining.</returns>
    public Schedule WhenAddedInEditor<T>(AddedInEditor<T> fill)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(fill);
        ComponentType<T> type = World.Component<T>();

        void Fill(World world, ulong entity)
        {
            int size = ComponentType<T>.Size;
            Span<byte> bytes = size <= 1024 ? stackalloc byte[size] : new byte[size];
            world.ReadComponent(entity, type.Id, bytes);
            T added = MemoryMarshal.Read<T>(bytes);
            fill(world, entity, ref added);
            MemoryMarshal.Write(bytes, in added);
            world.WriteComponent(entity, type.Id, 0, bytes);
        }

        _addedInEditor.Add((type.Id, Fill));
        World.FillsWhenAdded(type.Id, Fill);
        return this;
    }

    /// <summary>Lets go of what this schedule asked to be done to components the editor adds.</summary>
    private void ForgetAddedInEditor()
    {
        foreach ((ComponentId component, Action<World, ulong> fill) in _addedInEditor)
        {
            World.ForgetFillWhenAdded(component, fill);
        }

        foreach ((ComponentId component, Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2> follow) in _resizedInEditor)
        {
            World.ForgetFollowSpriteResize(component, follow);
        }

        _addedInEditor.Clear();
        _resizedInEditor.Clear();
    }
}

/// <remarks>What plugins do to a component the editor adds; see <see cref="Schedule.WhenAddedInEditor{T}"/>.</remarks>
public sealed partial class World
{
    private readonly Dictionary<uint, List<Action<World, ulong>>> _fillsWhenAdded = [];

    /// <summary>
    /// Fills <paramref name="component"/>, just put on <paramref name="entity"/> by the editor, as the
    /// plugins asked (<see cref="Schedule.WhenAddedInEditor{T}"/>): what the editor calls as it adds
    /// one, and nothing else. Engine thread.
    /// </summary>
    public void FillAddedInEditor(ulong entity, ComponentId component)
    {
        ThrowIfDisposed();
        if (!_fillsWhenAdded.TryGetValue(component.Value, out List<Action<World, ulong>>? fills))
        {
            return;
        }

        foreach (Action<World, ulong> fill in fills.ToArray())
        {
            try
            {
                fill(this, entity);
            }
            catch (Exception failed) when (failed is not OutOfMemoryException)
            {
                Log.Write(LogSeverity.Warning, "editor", $"{NameOf(component)} added to an entity could not be filled from it: {failed.Message}");
            }
        }
    }

    private readonly Dictionary<uint, List<Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2>>> _followsSpriteResize = [];

    /// <summary>
    /// Changes what is on <paramref name="entity"/> as the plugins asked
    /// (<see cref="Schedule.WhenSpriteResizedInEditor{T}"/>), its sprite just resized by the editor
    /// from <paramref name="from"/> to <paramref name="to"/>: what the editor calls as it resizes one,
    /// and nothing else. Nothing where the size did not change. Engine thread.
    /// </summary>
    public void FollowSpriteResize(ulong entity, System.Numerics.Vector2 from, System.Numerics.Vector2 to)
    {
        ThrowIfDisposed();
        if (from == to || _followsSpriteResize.Count == 0)
        {
            return;
        }

        foreach (ComponentId component in ComponentsOf(entity))
        {
            if (!_followsSpriteResize.TryGetValue(component.Value, out var follows))
            {
                continue;
            }

            foreach (Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2> follow in follows.ToArray())
            {
                try
                {
                    follow(this, entity, from, to);
                }
                catch (Exception failed) when (failed is not OutOfMemoryException)
                {
                    Log.Write(LogSeverity.Warning, "editor", $"{NameOf(component)} could not follow its sprite's new size: {failed.Message}");
                }
            }
        }
    }

    internal void FollowsSpriteResize(ComponentId component, Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2> follow)
    {
        if (!_followsSpriteResize.TryGetValue(component.Value, out var follows))
        {
            follows = [];
            _followsSpriteResize[component.Value] = follows;
        }

        follows.Add(follow);
    }

    internal void ForgetFollowSpriteResize(ComponentId component, Action<World, ulong, System.Numerics.Vector2, System.Numerics.Vector2> follow)
    {
        if (_followsSpriteResize.TryGetValue(component.Value, out var follows))
        {
            follows.Remove(follow);
            if (follows.Count == 0)
            {
                _followsSpriteResize.Remove(component.Value);
            }
        }
    }

    internal void FillsWhenAdded(ComponentId component, Action<World, ulong> fill)
    {
        if (!_fillsWhenAdded.TryGetValue(component.Value, out List<Action<World, ulong>>? fills))
        {
            fills = [];
            _fillsWhenAdded[component.Value] = fills;
        }

        fills.Add(fill);
    }

    internal void ForgetFillWhenAdded(ComponentId component, Action<World, ulong> fill)
    {
        if (_fillsWhenAdded.TryGetValue(component.Value, out List<Action<World, ulong>>? fills))
        {
            fills.Remove(fill);
            if (fills.Count == 0)
            {
                _fillsWhenAdded.Remove(component.Value);
            }
        }
    }
}
