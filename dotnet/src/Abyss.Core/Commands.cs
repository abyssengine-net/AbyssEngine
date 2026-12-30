using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Abyss.Native;

namespace Abyss.Core;

/// <summary>
/// A registered set of component types that entities can be created with, given, or stripped of,
/// validated once at setup rather than mid-frame.
/// </summary>
/// <param name="Value">The native archetype id.</param>
[ProcessLocal]
public readonly record struct Archetype(uint Value);

/// <summary>What a system is allowed to change about the shape of the world.</summary>
/// <remarks>
/// Apart from the query terms, so a system spawning projectiles does not conflict with every reader of
/// their components. No part of the conflict analysis, as commands apply after the frame in schedule
/// order; it keeps a system from changing what queries an entity matches without naming the
/// components. Declaring nothing (<see cref="None"/>) records nothing; <see cref="Everything"/> is the escape.
/// </remarks>
public readonly struct StructuralAccess
{
    [Flags]
    private enum Permission
    {
        None = 0,
        Despawn = 1,
        Reparent = 2,
        Unrestricted = 4,
        SetMesh = 8,
        SetMaterial = 16,
        SetScene = 32,
        Instantiate = 64,
        Animate = 128,
        SetName = 256,
    }

    private readonly uint[]? _archetypes;
    private readonly Permission _permissions;

    private StructuralAccess(uint[]? archetypes, Permission permissions)
    {
        _archetypes = archetypes;
        _permissions = permissions;
    }

    /// <summary>Declares no structural change at all. The default.</summary>
    public static StructuralAccess None => default;

    /// <summary>Declares that anything goes, for a system whose restructuring cannot be enumerated: an escape seen at the call site.</summary>
    public static StructuralAccess Everything => new(null, Permission.Unrestricted);

    /// <summary>Declares that the system may spawn, add, or remove these archetypes.</summary>
    public static StructuralAccess Using(params ReadOnlySpan<Archetype> archetypes)
    {
        var ids = new uint[archetypes.Length];
        for (int i = 0; i < archetypes.Length; i++)
        {
            ids[i] = archetypes[i].Value;
        }

        return new StructuralAccess(ids, Permission.None);
    }

    /// <summary>The same declaration, also permitting despawns, which name no archetype.</summary>
    public StructuralAccess AndDespawn => new(_archetypes, _permissions | Permission.Despawn);

    /// <summary>The same declaration, also permitting parenting and unparenting.</summary>
    public StructuralAccess AndReparent => new(_archetypes, _permissions | Permission.Reparent);

    /// <summary>The same declaration, also permitting entities to be given a mesh, whose components hold asset handles no archetype names.</summary>
    public StructuralAccess AndSetMesh => new(_archetypes, _permissions | Permission.SetMesh);

    /// <summary>
    /// The same declaration, also permitting entities to be given a material of their own, as a copy of one
    /// is for (<see cref="CommandBuffer.SetMaterial(ulong, MaterialId)"/>).
    /// </summary>
    public StructuralAccess AndSetMaterial => new(_archetypes, _permissions | Permission.SetMaterial);

    /// <summary>
    /// The same declaration, also permitting entities to be put in a scene or taken out of one, a component
    /// no archetype names: spawning into a scene needs it too (<see cref="CommandBuffer.Spawn(Archetype, int, SceneId)"/>).
    /// </summary>
    public StructuralAccess AndSetScene => new(_archetypes, _permissions | Permission.SetScene);

    /// <summary>
    /// The same declaration, also permitting instances of prefabs to be made, of whatever the prefab is made
    /// of (<see cref="CommandBuffer.Instantiate"/>).
    /// </summary>
    public StructuralAccess AndInstantiate => new(_archetypes, _permissions | Permission.Instantiate);

    /// <summary>
    /// The same declaration, also permitting clips to be played and stopped, on Bevy's player, which no
    /// archetype names (<see cref="CommandBuffer.Play"/>).
    /// </summary>
    public StructuralAccess AndAnimate => new(_archetypes, _permissions | Permission.Animate);

    /// <summary>
    /// The same declaration, also permitting entities to be named or their names taken away: Bevy's
    /// <c>Name</c>, which moves an entity between archetypes (<see cref="CommandBuffer.SetName"/>).
    /// </summary>
    public StructuralAccess AndSetName => new(_archetypes, _permissions | Permission.SetName);

    internal bool IsUnrestricted => (_permissions & Permission.Unrestricted) != 0;

    internal bool AllowsDespawn => IsUnrestricted || (_permissions & Permission.Despawn) != 0;

    internal bool AllowsReparent => IsUnrestricted || (_permissions & Permission.Reparent) != 0;

    internal bool AllowsSetMesh => IsUnrestricted || (_permissions & Permission.SetMesh) != 0;

    internal bool AllowsSetMaterial => IsUnrestricted || (_permissions & Permission.SetMaterial) != 0;

    internal bool AllowsSetScene => IsUnrestricted || (_permissions & Permission.SetScene) != 0;

    internal bool AllowsInstantiate => IsUnrestricted || (_permissions & Permission.Instantiate) != 0;

    internal bool AllowsAnimate => IsUnrestricted || (_permissions & Permission.Animate) != 0;

    internal bool AllowsSetName => IsUnrestricted || (_permissions & Permission.SetName) != 0;

    internal bool Allows(Archetype archetype)
    {
        if (IsUnrestricted)
        {
            return true;
        }

        // A linear scan over a handful of ids, checked once per recorded command rather than once
        // per entity - a set would cost more to allocate than it saves.
        foreach (uint id in _archetypes ?? [])
        {
            if (id == archetype.Value)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Renders the declaration for an error message.</summary>
    internal string Describe()
    {
        if (IsUnrestricted)
        {
            return "everything";
        }

        var parts = new List<string>();
        if (_archetypes is { Length: > 0 })
        {
            parts.Add($"archetypes [{string.Join(", ", _archetypes)}]");
        }

        if ((_permissions & Permission.Despawn) != 0)
        {
            parts.Add("despawn");
        }

        if ((_permissions & Permission.Reparent) != 0)
        {
            parts.Add("reparent");
        }

        if ((_permissions & Permission.SetMesh) != 0)
        {
            parts.Add("set mesh");
        }

        if ((_permissions & Permission.SetMaterial) != 0)
        {
            parts.Add("set material");
        }

        if ((_permissions & Permission.SetScene) != 0)
        {
            parts.Add("set scene");
        }

        if ((_permissions & Permission.Instantiate) != 0)
        {
            parts.Add("instantiate");
        }

        if ((_permissions & Permission.Animate) != 0)
        {
            parts.Add("animate");
        }

        return parts.Count == 0 ? "nothing" : string.Join(" + ", parts);
    }
}

/// <summary>Records entity creation and removal for the engine to apply at the end of the frame.</summary>
/// <remarks>
/// A spawn moves entities between tables and can reallocate columns under the spans systems iterate, so
/// commands are recorded and applied when no chunk pointer is out. The buffer is managed memory crossing
/// once a frame, not once a spawn; each system has its own, applied in schedule order.
/// </remarks>
public sealed partial class CommandBuffer
{
    private readonly World _world;
    private readonly List<NativeCommandHeader> _headers = [];
    private readonly List<(int At, InstanceAsk Ask)> _instances = [];
    private byte[] _data = new byte[1024];
    private int _used;
    private int _reserved;

    private readonly string _owner;
    private readonly StructuralAccess _access;

    internal CommandBuffer(World world, string owner, StructuralAccess access)
    {
        _world = world;
        _owner = owner;
        _access = access;
    }

    /// <summary>
    /// Refuses a command the owning system did not declare, as it is recorded, so the exception carries the
    /// caller's stack; reported as a system failure, and the frame goes on.
    /// </summary>
    private void Require(bool allowed, string what)
    {
        // Every recording comes through here, and a buffer is one system's, written by one thread.
        ParallelBody.ThrowIfInside("A command buffer");
        if (allowed)
        {
            return;
        }

        throw new InvalidOperationException(
            $"System '{_owner}' recorded {what}, which it did not declare. It declared " +
            $"{_access.Describe()}. Pass the archetypes it restructures as the `structural` " +
            "argument when adding it — StructuralAccess.Using(archetype), with .AndDespawn, " +
            ".AndReparent, .AndSetMesh, .AndSetMaterial, .AndSetScene, .AndSetName or .AndInstantiate as needed — or " +
            "StructuralAccess.Everything to opt out of the check.");
    }

    /// <summary>The world this buffer applies to, which a system's assets are reached through.</summary>
    internal World World => _world;

    /// <summary>Number of commands recorded and not yet applied.</summary>
    public int Count => _headers.Count + _instances.Count;

    /// <summary>Whether anything has been recorded.</summary>
    public bool IsEmpty => Count == 0;

    /// <summary>
    /// Records the creation of <paramref name="count"/> entities, returning spans to fill with their initial
    /// values: one command, one payload. The spans point into the buffer, valid until its next recording.
    /// </summary>
    /// <param name="archetype">The component set the new entities will carry.</param>
    /// <param name="count">How many to create.</param>
    public SpawnBatch Spawn(Archetype archetype, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Require(_access.Allows(archetype), $"a spawn of archetype {archetype.Value}");

        int components = _world.ArchetypeComponentCount(archetype);
        Span<uint> offsets = components <= 16 ? stackalloc uint[components] : new uint[components];

        int total = _world.ArchetypeLayout(archetype, count, offsets);
        int start = Reserve(total);

        // Each new value as its component starts: a C# struct's field initializers, or zero.
        _world.FillStarts(archetype, _data.AsSpan(start, total), offsets, count);

        // Ids are reserved now, not when the command is applied, so the caller can reference what
        // it is creating during the same frame. They live at the start of the payload, which is
        // where the native side reads them when it spawns at them.
        Span<ulong> entities = MemoryMarshal.Cast<byte, ulong>(
            _data.AsSpan(start, count * sizeof(ulong)));

        _world.ReserveEntities(entities);
        _reserved += count;

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.Spawn,
            Archetype = archetype.Value,
            Count = (uint)count,
            DataOffset = (uint)start,
        });

        return new SpawnBatch(this, start, count, offsets.ToArray());
    }

    /// <summary>
    /// Records the creation of <paramref name="count"/> entities in a scene, there from the frame they appear and
    /// gone when it is unloaded; a scene unloaded before the buffer applies leaves them in none. The spans
    /// are <see cref="Spawn(Archetype, int)"/>'s, valid until the next recording.
    /// </summary>
    /// <param name="archetype">The component set the new entities will carry.</param>
    /// <param name="count">How many to create.</param>
    /// <param name="scene">The scene they are in; <see cref="SceneId.None"/> for none.</param>
    public SpawnBatch Spawn(Archetype archetype, int count, SceneId scene)
    {
        if (scene == SceneId.None)
        {
            return Spawn(archetype, count);
        }

        Require(_access.AllowsSetScene, "a spawn into a scene");

        SpawnBatch batch = Spawn(archetype, count);
        RecordScene(batch.Entities, scene);

        // Its spans are found in the buffer when they are asked for, so the payload growing above
        // has moved nothing the caller holds yet.
        return batch;
    }

    /// <summary>
    /// Records the creation of <paramref name="count"/> entities in a scene, the one at
    /// <paramref name="at"/> at an id reserved before: an instance's top, reserved when the instance
    /// was asked for and given to whoever asked.
    /// </summary>
    internal SpawnBatch SpawnInto(Archetype archetype, int count, SceneId scene, int at, ulong reserved)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(at);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(at, count);
        Require(_access.Allows(archetype), $"a spawn of archetype {archetype.Value}");

        int components = _world.ArchetypeComponentCount(archetype);
        Span<uint> offsets = components <= 16 ? stackalloc uint[components] : new uint[components];

        int total = _world.ArchetypeLayout(archetype, count, offsets);
        int start = Reserve(total);
        _world.FillStarts(archetype, _data.AsSpan(start, total), offsets, count);

        Span<ulong> entities = MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start, count * sizeof(ulong)));
        _world.ReserveEntities(entities[..at]);
        entities[at] = reserved;
        _world.ReserveEntities(entities[(at + 1)..]);
        _reserved += count;

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.Spawn,
            Archetype = archetype.Value,
            Count = (uint)count,
            DataOffset = (uint)start,
        });

        var batch = new SpawnBatch(this, start, count, offsets.ToArray());
        if (scene != SceneId.None)
        {
            Require(_access.AllowsSetScene, "a spawn into a scene");
            RecordScene(batch.Entities, scene);
        }

        return batch;
    }

    /// <summary>
    /// Records instantiating a prefab and returns its top entity: at <paramref name="position"/> with
    /// <paramref name="rotation"/>, relative to <paramref name="parent"/> when given, at the prefab's scale.
    /// </summary>
    /// <remarks>
    /// It is built when the buffer applies, at its place in the recording, so later commands find it. A
    /// prefab still loading is built once loaded, and commands on the top entity before then are skipped.
    /// The instance holds the prefab until built, so releasing the prefab at once is safe. See
    /// <see cref="World.LoadPrefab(string)"/>.
    /// </remarks>
    /// <param name="prefab">A prefab loaded or loading, and not released.</param>
    /// <param name="position">Its position, relative to its parent if it has one.</param>
    /// <param name="rotation">Its rotation, relative to its parent if it has one.</param>
    /// <param name="parent">Its parent; zero for none.</param>
    /// <param name="scene">The scene it belongs to and is unloaded with; <see cref="SceneId.None"/> for none.</param>
    /// <exception cref="InvalidOperationException">The prefab was released or never loaded, or the system did not declare <see cref="StructuralAccess.AndInstantiate"/>.</exception>
    public ulong Instantiate(PrefabId prefab, Vector3 position, Quaternion rotation, ulong parent = 0, SceneId scene = default)
    {
        Require(_access.AllowsInstantiate, $"an instance of {prefab}");

        ulong root = _world.Prefabs.Reserve(prefab);
        _instances.Add((_headers.Count, new InstanceAsk(root, prefab, position, rotation, parent, scene)));
        return root;
    }

    /// <summary>
    /// Records placing again an instance of <paramref name="prefab"/> built before, its top <paramref name="root"/>, at
    /// <paramref name="position"/> with <paramref name="rotation"/>, its scale as it is: a stand-in a replay spawns again
    /// (<see cref="GameNetwork.Spawn"/>), placed where the replay's spawn says at the place in the recording an instance
    /// would be built, so what was recorded after it finds it there.
    /// </summary>
    internal void InstantiateAgain(ulong root, PrefabId prefab, Vector3 position, Quaternion rotation)
    {
        Require(_access.AllowsInstantiate, $"an instance of {prefab}");
        _instances.Add((_headers.Count, new InstanceAsk(root, prefab, position, rotation, 0, SceneId.None, Again: true)));
    }

    /// <summary>
    /// Records putting one entity with no parent, and everything under it, in a scene. One with a parent is
    /// skipped, as a child is in its parent's scene; so are an entity gone and a scene unloaded by then.
    /// </summary>
    public void MoveToScene(ulong entity, SceneId scene)
    {
        ReadOnlySpan<ulong> one = new(in entity);
        MoveToScene(one, scene);
    }

    /// <summary>Records putting several entities with no parent, and everything under each, in a scene.</summary>
    public void MoveToScene(ReadOnlySpan<ulong> entities, SceneId scene)
    {
        Require(_access.AllowsSetScene, "a move to a scene");
        RecordScene(entities, scene);
    }

    /// <summary>
    /// Records taking one entity with no parent, and everything under it, out of every scene, so no
    /// unload takes it.
    /// </summary>
    public void LeaveScene(ulong entity) => MoveToScene(entity, SceneId.None);

    /// <summary>The command that puts entities in a scene, or in none for <see cref="SceneId.None"/>.</summary>
    private void RecordScene(ReadOnlySpan<ulong> entities, SceneId scene)
    {
        if (entities.IsEmpty)
        {
            return;
        }

        int entityBytes = entities.Length * sizeof(ulong);

        // The ids are copied before the payload grows: they may be the spawn's own, in the buffer
        // that growing moves.
        ulong[] ids = entities.ToArray();
        int start = Reserve(2 * entityBytes);
        MemoryMarshal.AsBytes(ids.AsSpan()).CopyTo(_data.AsSpan(start));
        MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start + entityBytes, entityBytes)).Fill(scene.Value);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetScene,
            Archetype = 0,
            Count = (uint)entities.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records giving <paramref name="entities"/> the archetype's components, returning spans to fill with the
    /// values: one an entity carries is overwritten, an entity gone is skipped (<see cref="CommandOutcome.Added"/>).
    /// The spans are a spawn's, valid until the next recording.
    /// </summary>
    /// <param name="archetype">The components to give them.</param>
    /// <param name="entities">The entities to change.</param>
    public ComponentBatch AddComponents(Archetype archetype, ReadOnlySpan<ulong> entities)
    {
        Require(_access.Allows(archetype), $"an add of archetype {archetype.Value}");

        int count = entities.Length;
        int components = _world.ArchetypeComponentCount(archetype);
        Span<uint> offsets = components <= 16 ? stackalloc uint[components] : new uint[components];

        int total = _world.ArchetypeLayout(archetype, count, offsets);
        int start = Reserve(total);

        // Each added value as its component starts, as a spawn's are.
        _world.FillStarts(archetype, _data.AsSpan(start, total), offsets, count);

        // The ids are supplied by the caller rather than reserved, but they sit where a spawn's
        // reserved ids sit: the native side reads both from the head of the payload.
        MemoryMarshal.AsBytes(entities).CopyTo(_data.AsSpan(start));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.AddComponents,
            Archetype = archetype.Value,
            Count = (uint)count,
            DataOffset = (uint)start,
        });

        return new ComponentBatch(this, start, count, offsets.ToArray());
    }

    /// <summary>Records taking the archetype's components away from one entity.</summary>
    public void RemoveComponents(Archetype archetype, ulong entity)
    {
        ReadOnlySpan<ulong> one = new(in entity);
        RemoveComponents(archetype, one);
    }

    /// <summary>
    /// Records taking the archetype's components away from several entities; a component one lacks, or an
    /// entity gone, is ignored, as several systems decide things independently in a frame.
    /// </summary>
    public void RemoveComponents(Archetype archetype, ReadOnlySpan<ulong> entities)
    {
        Require(_access.Allows(archetype), $"a remove of archetype {archetype.Value}");

        if (entities.IsEmpty)
        {
            return;
        }

        int start = Reserve(entities.Length * sizeof(ulong));
        MemoryMarshal.AsBytes(entities).CopyTo(_data.AsSpan(start));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.RemoveComponents,
            Archetype = archetype.Value,
            Count = (uint)entities.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records giving <paramref name="entity"/>'s list <paramref name="items"/>, in place of what it
    /// holds: what an entity spawned with a list, which is empty, is filled with. An entity that has
    /// gone by the time the buffer is applied, or carries no such list, is skipped.
    /// </summary>
    public void SetList<T>(ulong entity, ListType<T> list, ReadOnlySpan<T> items)
        where T : unmanaged
    {
        Require(allowed: true, "a list set");

        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(items);
        int start = Reserve((2 * sizeof(ulong)) + bytes.Length);
        BitConverter.TryWriteBytes(_data.AsSpan(start), entity);
        BitConverter.TryWriteBytes(_data.AsSpan(start + sizeof(ulong)), (ulong)items.Length);
        bytes.CopyTo(_data.AsSpan(start + (2 * sizeof(ulong))));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetList,
            Archetype = list.Id.Value,
            Count = 1,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records naming <paramref name="entity"/> <paramref name="name"/>, or taking its name away for an empty one,
    /// as a name given in place would move the entity under the spans held. An entity gone is skipped. Needs
    /// <see cref="StructuralAccess.AndSetName"/>.
    /// </summary>
    public void SetName(ulong entity, ReadOnlySpan<char> name)
    {
        Require(_access.AllowsSetName, "naming an entity");

        int length = System.Text.Encoding.UTF8.GetByteCount(name);
        int start = Reserve((2 * sizeof(ulong)) + length);
        BitConverter.TryWriteBytes(_data.AsSpan(start), entity);
        BitConverter.TryWriteBytes(_data.AsSpan(start + sizeof(ulong)), (ulong)length);
        System.Text.Encoding.UTF8.GetBytes(name, _data.AsSpan(start + (2 * sizeof(ulong))));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetName,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
    }

    /// <summary>Records making <paramref name="child"/> a child of <paramref name="parent"/>.</summary>
    public void SetParent(ulong child, ulong parent)
    {
        ReadOnlySpan<ulong> one = new(in child);
        ReadOnlySpan<ulong> other = new(in parent);
        SetParent(one, other);
    }

    /// <summary>
    /// Records making each of <paramref name="children"/> a child of the matching parent, whose transform Bevy's
    /// propagation composes onto the child's (<see cref="World.RunBevyFrame"/>). A pair naming a parent or child
    /// gone is skipped whole.
    /// </summary>
    /// <exception cref="ArgumentException">The two spans are different lengths.</exception>
    public void SetParent(ReadOnlySpan<ulong> children, ReadOnlySpan<ulong> parents)
    {
        Require(_access.AllowsReparent, "a reparent");

        if (children.Length != parents.Length)
        {
            throw new ArgumentException(
                $"Each child needs a parent: {children.Length} children were given with " +
                $"{parents.Length} parents.",
                nameof(parents));
        }

        if (children.IsEmpty)
        {
            return;
        }

        int start = Reserve(children.Length * 2 * sizeof(ulong));
        MemoryMarshal.AsBytes(children).CopyTo(_data.AsSpan(start));
        MemoryMarshal.AsBytes(parents).CopyTo(_data.AsSpan(start + (children.Length * sizeof(ulong))));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetParent,
            Archetype = 0,
            Count = (uint)children.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>Records giving one entity a mesh and a material.</summary>
    public void SetMesh(ulong entity, MeshId mesh, MaterialId material)
    {
        ReadOnlySpan<ulong> one = new(in entity);
        SetMesh(one, mesh, material);
    }

    /// <summary>Records giving several entities the same mesh and material, the common case.</summary>
    public void SetMesh(ReadOnlySpan<ulong> entities, MeshId mesh, MaterialId material)
    {
        if (entities.IsEmpty)
        {
            return;
        }

        Span<ulong> meshes = entities.Length <= 64
            ? stackalloc ulong[entities.Length]
            : new ulong[entities.Length];
        Span<ulong> materials = entities.Length <= 64
            ? stackalloc ulong[entities.Length]
            : new ulong[entities.Length];

        meshes.Fill(mesh.Value);
        materials.Fill(material.Value);

        SetMesh(entities, meshes, materials);
    }

    /// <summary>Records giving each entity its own mesh and material.</summary>
    /// <remarks>
    /// Not an <see cref="AddComponents"/>: the components hold asset handles, so the engine makes them from the
    /// ids. An entity gone is skipped; an id naming no asset is an error. A material of <c>default</c> keeps the
    /// entity's and changes only its mesh; a mesh of <c>default</c> leaves an empty <c>Mesh3d</c>. The mesh brings
    /// a transform, which <c>Mesh3d</c> requires, at the origin where there was none.
    /// </remarks>
    /// <exception cref="ArgumentException">The three spans are not the same length.</exception>
    public void SetMesh(
        ReadOnlySpan<ulong> entities,
        ReadOnlySpan<ulong> meshes,
        ReadOnlySpan<ulong> materials)
    {
        Require(_access.AllowsSetMesh, "giving an entity a mesh");

        if (entities.Length != meshes.Length || entities.Length != materials.Length)
        {
            throw new ArgumentException(
                $"Each entity needs a mesh and a material: {entities.Length} entities were given " +
                $"with {meshes.Length} meshes and {materials.Length} materials.",
                nameof(meshes));
        }

        if (entities.IsEmpty)
        {
            return;
        }

        int entityBytes = entities.Length * sizeof(ulong);
        int assetBytes = entities.Length * sizeof(ulong);

        int start = Reserve(entityBytes + (2 * assetBytes));
        MemoryMarshal.AsBytes(entities).CopyTo(_data.AsSpan(start));
        MemoryMarshal.AsBytes(meshes).CopyTo(_data.AsSpan(start + entityBytes));
        MemoryMarshal.AsBytes(materials).CopyTo(_data.AsSpan(start + entityBytes + assetBytes));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetMesh,
            Archetype = 0,
            Count = (uint)entities.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records playing a clip on an animator, and returns the action it plays as: faded in from what it
    /// was playing over <paramref name="fade"/> seconds, or cut to at once for zero; looping or once as
    /// <paramref name="loop"/> says, or as the clip's own Loop setting says for null.
    /// </summary>
    /// <remarks>
    /// Playing what is already playing continues it, so a system may record it every frame. A removed
    /// animator is skipped, and one that does not exist yet (a prefab instance made this frame) plays it
    /// once it does. Under a controller it plays on <paramref name="layer"/> at
    /// <paramref name="priority"/> (<see cref="World.Play"/>). The action is <see cref="ActionState.Unknown"/>
    /// to <see cref="World.StateOf(AnimationAction)"/> until the buffer applies, and a flow waits for it with
    /// <c>Ended</c>. Needs <see cref="StructuralAccess.AndAnimate"/>.
    /// </remarks>
    /// <param name="entity">The animator.</param>
    /// <param name="clip">The clip.</param>
    /// <param name="fade">The fade-in time in seconds; zero or more.</param>
    /// <param name="loop">Whether it loops; null for the clip's setting.</param>
    /// <param name="layer">The controller layer it plays on, by name; null for the first.</param>
    /// <param name="priority">Its priority: a clip playing on its layer is replaced only by one of equal or higher priority.</param>
    /// <exception cref="ArgumentOutOfRangeException">The fade is negative or not a number.</exception>
    public AnimationAction Play(ulong entity, ClipId clip, float fade = 0, bool? loop = null, string? layer = null, int priority = 0)
    {
        Require(_access.AllowsAnimate, "playing a clip");
        if (!float.IsFinite(fade) || fade < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fade), fade, "A clip is faded in over zero seconds or more.");
        }

        ulong action = _world.NextRecordedAction();
        int start = Reserve(6 * sizeof(ulong));
        Span<ulong> payload = MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start, 6 * sizeof(ulong)));
        payload[0] = entity;
        payload[1] = clip.Value;
        payload[2] = BitConverter.SingleToUInt32Bits(fade) | ((ulong)World.LoopOf(loop) << 32);
        payload[3] = World.LayerOf(layer);
        payload[4] = (uint)priority;
        payload[5] = action;

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.PlayClip,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
        return new AnimationAction(entity, action);
    }

    /// <summary>
    /// Records stopping every clip an animator plays, at once; on one a controller runs, what code
    /// played on <paramref name="layer"/>, or on every layer for null. See <see cref="World.Stop"/>.
    /// </summary>
    /// <remarks>A system records it once it declares <see cref="StructuralAccess.AndAnimate"/>.</remarks>
    /// <param name="entity">The animator.</param>
    /// <param name="layer">The controller's layer whose action is stopped, by its name; null for every layer's.</param>
    public void Stop(ulong entity, string? layer = null)
    {
        Require(_access.AllowsAnimate, "stopping a clip");

        int start = Reserve(2 * sizeof(ulong));
        Span<ulong> payload = MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start, 2 * sizeof(ulong)));
        payload[0] = entity;
        payload[1] = World.LayerOf(layer);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.StopClips,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records laying a layer of an animator a controller runs over the layers under it as much as
    /// <paramref name="weight"/>, going there over <paramref name="fade"/> seconds. See
    /// <see cref="World.SetLayerWeight"/>.
    /// </summary>
    /// <remarks>A system records it once it declares <see cref="StructuralAccess.AndAnimate"/>.</remarks>
    /// <param name="entity">The animator.</param>
    /// <param name="layer">The layer, by its name.</param>
    /// <param name="weight">How much of it is laid over: held to 0 to 1.</param>
    /// <param name="fade">How long it takes to get there, in seconds; zero or more.</param>
    /// <exception cref="ArgumentOutOfRangeException">The weight is not a number, or the fade is negative or not a number.</exception>
    public void SetLayerWeight(ulong entity, string layer, float weight, float fade = 0)
    {
        Require(_access.AllowsAnimate, "weighing a layer");
        ArgumentException.ThrowIfNullOrEmpty(layer);
        if (!float.IsFinite(weight))
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "A layer weighs a number from 0 to 1.");
        }

        if (!float.IsFinite(fade) || fade < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fade), fade, "A layer's weight changes over zero seconds or more.");
        }

        int start = Reserve(3 * sizeof(ulong));
        Span<ulong> payload = MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start, 3 * sizeof(ulong)));
        payload[0] = entity;
        payload[1] = World.LayerOf(layer);
        payload[2] = BitConverter.SingleToUInt32Bits(weight) | ((ulong)BitConverter.SingleToUInt32Bits(fade) << 32);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetLayerWeight,
            Archetype = 0,
            Count = 1,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Records giving one entity a material, keeping its mesh: what a copy of a material is for
    /// (<see cref="World.CopyMaterial"/>). An entity gone is skipped, an id naming no material is an error, and
    /// one released this frame is still given, as nothing goes before the frame's commands run.
    /// </summary>
    public void SetMaterial(ulong entity, MaterialId material)
    {
        ReadOnlySpan<ulong> one = new(in entity);
        SetMaterial(one, material);
    }

    /// <summary>Records giving several entities the same material, keeping their meshes.</summary>
    public void SetMaterial(ReadOnlySpan<ulong> entities, MaterialId material)
    {
        Require(_access.AllowsSetMaterial, "giving an entity a material");

        if (entities.IsEmpty)
        {
            return;
        }

        int entityBytes = entities.Length * sizeof(ulong);

        int start = Reserve(2 * entityBytes);
        MemoryMarshal.AsBytes(entities).CopyTo(_data.AsSpan(start));
        MemoryMarshal.Cast<byte, ulong>(_data.AsSpan(start + entityBytes, entityBytes)).Fill(material.Value);

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.SetMaterial,
            Archetype = 0,
            Count = (uint)entities.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>Records detaching one entity from its parent.</summary>
    public void ClearParent(ulong child)
    {
        ReadOnlySpan<ulong> one = new(in child);
        ClearParent(one);
    }

    /// <summary>Records detaching several entities from their parents.</summary>
    /// <remarks>An entity that has no parent is reached and left alone, which is not an error.</remarks>
    public void ClearParent(ReadOnlySpan<ulong> children)
    {
        Require(_access.AllowsReparent, "an unparent");

        if (children.IsEmpty)
        {
            return;
        }

        int start = Reserve(children.Length * sizeof(ulong));
        MemoryMarshal.AsBytes(children).CopyTo(_data.AsSpan(start));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.ClearParent,
            Archetype = 0,
            Count = (uint)children.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>Records the removal of one entity; one already gone, as another system decided the same, is ignored.</summary>
    public void Despawn(ulong entity)
    {
        // The batch path, so the declaration check is made in one place.
        ReadOnlySpan<ulong> one = new(in entity);
        Despawn(one);
    }

    /// <summary>Records the removal of several entities in one command.</summary>
    public void Despawn(ReadOnlySpan<ulong> entities)
    {
        Require(_access.AllowsDespawn, "a despawn");

        if (entities.IsEmpty)
        {
            return;
        }

        int start = Reserve(entities.Length * sizeof(ulong));
        MemoryMarshal.AsBytes(entities).CopyTo(_data.AsSpan(start));

        _headers.Add(new NativeCommandHeader
        {
            Kind = (uint)CommandKind.Despawn,
            Archetype = 0,
            Count = (uint)entities.Length,
            DataOffset = (uint)start,
        });
    }

    /// <summary>
    /// Discards everything recorded without applying it, releasing reserved entity ids, though Bevy 0.20.1
    /// does not reuse them (<c>command::release</c> in the Rust core).
    /// </summary>
    public void Clear()
    {
        ReleaseReservations(0);
        Abandon(0);
        _headers.Clear();
        _used = 0;
    }

    /// <summary>Gives back the instances recorded from <paramref name="from"/> on, which will not be built.</summary>
    private void Abandon(int from)
    {
        for (int at = from; at < _instances.Count; at++)
        {
            // One placed again was built before and holds nothing.
            if (!_instances[at].Ask.Again)
            {
                _world.Prefabs.Abandon(_instances[at].Ask);
            }
        }

        _instances.Clear();
    }

    /// <summary>Hands back the ids of any spawn command from <paramref name="from"/> on, which will not be applied.</summary>
    private void ReleaseReservations(int from)
    {
        if (_reserved == 0)
        {
            return;
        }

        foreach (NativeCommandHeader header in CollectionsMarshal.AsSpan(_headers)[from..])
        {
            if (header.Kind != (uint)CommandKind.Spawn)
            {
                continue;
            }

            ReadOnlySpan<ulong> entities = MemoryMarshal.Cast<byte, ulong>(
                _data.AsSpan((int)header.DataOffset, (int)header.Count * sizeof(ulong)));

            _world.ReleaseEntities(entities);
        }

        _reserved = 0;
    }

    /// <summary>
    /// Applies every recorded command and clears the buffer, which is validated whole natively first, so a
    /// malformed one changes nothing; cleared either way, so one bad command is not retried every frame.
    /// </summary>
    /// <returns>What the buffer did.</returns>
    internal unsafe CommandOutcome Apply()
    {
        if (_headers.Count == 0 && _instances.Count == 0)
        {
            return default;
        }

        // In pieces between the instances, each built where it was recorded, so what was recorded
        // after one finds it there.
        NativeCommandOutcome outcome = default;
        int from = 0;
        int asked = 0;
        try
        {
            for (; asked < _instances.Count; asked++)
            {
                (int at, InstanceAsk ask) = _instances[asked];
                Add(ref outcome, ApplyNative(from, at));
                from = at;
                if (ask.Again)
                {
                    _world.Prefabs.PlaceAgain(ask);
                }
                else
                {
                    _world.Prefabs.Ask(ask);
                }
            }

            Add(ref outcome, ApplyNative(from, _headers.Count));
        }
        catch
        {
            // The failed piece was validated before any of it ran, so its reserved ids, those after it and
            // the instances not yet asked for go back; what came before is in the world.
            ReleaseReservations(from);
            Abandon(asked);
            _reserved = 0;
            _headers.Clear();
            _used = 0;
            _world.RefreshVersion();
            throw;
        }

        // An instance still waiting for its prefab whose top this buffer despawned is never built.
        if (_world.PrefabsIfAny is { } prefabs)
        {
            foreach (NativeCommandHeader header in _headers)
            {
                if (header.Kind == (uint)CommandKind.Despawn)
                {
                    prefabs.Cancel(MemoryMarshal.Cast<byte, ulong>(_data.AsSpan((int)header.DataOffset, (int)header.Count * sizeof(ulong))));
                }
            }
        }

        // The spawn consumed the reserved ids, so they must *not* be released here; the entities
        // they name now exist. Reset without going through Clear, which releases.
        _reserved = 0;
        _headers.Clear();
        _instances.Clear();
        _used = 0;

        _world.RefreshVersion();
        return new CommandOutcome(
            (int)outcome.Spawned,
            (int)outcome.Despawned,
            (int)outcome.Added,
            (int)outcome.Removed);

        static void Add(ref NativeCommandOutcome total, NativeCommandOutcome piece)
        {
            total.Spawned += piece.Spawned;
            total.Despawned += piece.Despawned;
            total.Added += piece.Added;
            total.Removed += piece.Removed;
        }
    }

    /// <summary>Applies the commands from <paramref name="from"/> up to <paramref name="to"/>, validated natively as one before any of them runs.</summary>
    private unsafe NativeCommandOutcome ApplyNative(int from, int to)
    {
        NativeCommandOutcome outcome = default;
        if (to <= from)
        {
            return outcome;
        }

        Span<NativeCommandHeader> headers = CollectionsMarshal.AsSpan(_headers)[from..to];

        fixed (NativeCommandHeader* headerPointer = headers)
        fixed (byte* dataPointer = _data)
        {
            AbyssFfi.ThrowIfFailed(
                AbyssFfi.abyss_commands_apply(
                    _world.Handle,
                    headerPointer,
                    (uint)headers.Length,
                    dataPointer,
                    (uint)_used,
                    &outcome));
        }

        return outcome;
    }

    internal Span<byte> Data => _data.AsSpan();

    /// <summary>One component's column within a payload that carries values, as a spawn's and an add's are laid out alike.</summary>
    internal Span<T> Column<T>(int payloadStart, uint[] offsets, int component, int count)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(component);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(component, offsets.Length);

        int start = payloadStart + (int)offsets[component];
        return MemoryMarshal.Cast<byte, T>(_data.AsSpan(start, count * Unsafe.SizeOf<T>()));
    }

    /// <summary>
    /// One component's column as bytes, <paramref name="size"/> to a value, for a caller that has
    /// an id rather than a type.
    /// </summary>
    internal Span<byte> ColumnBytes(int payloadStart, uint[] offsets, int component, int count, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(component);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(component, offsets.Length);

        return _data.AsSpan(payloadStart + (int)offsets[component], count * size);
    }

    private int Reserve(int bytes)
    {
        // Payloads are aligned to 16, which covers every component alignment the engine accepts,
        // so a column's own alignment offset from here is always satisfied.
        int start = (_used + 15) & ~15;

        if (start + bytes > _data.Length)
        {
            int capacity = Math.Max(_data.Length * 2, start + bytes);
            Array.Resize(ref _data, capacity);
        }

        _data.AsSpan(start, bytes).Clear();
        _used = start + bytes;
        return start;
    }
}

/// <summary>
/// A pending batch of new entities, whose initial component values are written through spans: a
/// <c>ref struct</c>, as the spans die with the buffer's next recording.
/// </summary>
public readonly ref struct SpawnBatch
{
    private readonly CommandBuffer _buffer;
    private readonly int _start;
    private readonly uint[] _offsets;

    internal SpawnBatch(CommandBuffer buffer, int start, int count, uint[] offsets)
    {
        _buffer = buffer;
        _start = start;
        Count = count;
        _offsets = offsets;
    }

    /// <summary>Number of entities this batch creates.</summary>
    public int Count { get; }

    /// <summary>
    /// The ids of the entities this batch will create, available at once, so a system can name them this
    /// frame; the entities exist once the buffer applies.
    /// </summary>
    public ReadOnlySpan<ulong> Entities =>
        MemoryMarshal.Cast<byte, ulong>(_buffer.Data.Slice(_start, Count * sizeof(ulong)));

    /// <summary>The initial values of one component, by its index in the archetype, starting zeroed.</summary>
    public Span<T> GetSpan<T>(int component)
        where T : unmanaged =>
        _buffer.Column<T>(_start, _offsets, component, Count);

    /// <summary>
    /// The initial values of one component as bytes, <paramref name="size"/> to each entity: for a
    /// caller that knows the component by id and not by type, as a scene load does.
    /// </summary>
    internal Span<byte> GetBytes(int component, int size) =>
        _buffer.ColumnBytes(_start, _offsets, component, Count, size);
}

/// <summary>
/// A pending change to entities that already exist, whose new component values are written through
/// spans, laid out as a <see cref="SpawnBatch"/>'s; the entities are the caller's, not a result.
/// </summary>
public readonly ref struct ComponentBatch
{
    private readonly CommandBuffer _buffer;
    private readonly int _start;
    private readonly uint[] _offsets;

    internal ComponentBatch(CommandBuffer buffer, int start, int count, uint[] offsets)
    {
        _buffer = buffer;
        _start = start;
        Count = count;
        _offsets = offsets;
    }

    /// <summary>Number of entities this batch changes.</summary>
    public int Count { get; }

    /// <summary>
    /// The values one component will take, by its index in the archetype, starting zeroed, as an add
    /// overwrites what the entity had.
    /// </summary>
    public Span<T> GetSpan<T>(int component)
        where T : unmanaged =>
        _buffer.Column<T>(_start, _offsets, component, Count);
}

/// <summary>
/// What applying a command buffer did, each count of entities a command reached: ids no longer alive are
/// skipped, not failed.
/// </summary>
/// <param name="Spawned">Entities created.</param>
/// <param name="Despawned">Entities removed. Excludes ids that were already gone.</param>
/// <param name="Added">Live entities an add reached. Components they already carried were overwritten.</param>
/// <param name="Removed">Live entities a remove reached, whether or not they carried the components.</param>
public readonly record struct CommandOutcome(int Spawned, int Despawned, int Added, int Removed);
