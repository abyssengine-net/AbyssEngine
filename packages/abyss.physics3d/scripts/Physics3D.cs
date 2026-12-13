using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D as a game's code reaches it: <c>context.Services.Get&lt;Physics3D&gt;()</c>. Requests for a
/// body (a force, an impulse, a move) are applied at the next fixed step, before Jolt steps; a body's
/// velocities are its <see cref="Rigidbody3D"/>'s fields, set directly. Contacts, trigger events and
/// query results (rays, swept shapes, overlaps) describe the world as the last step left it.
/// </summary>
/// <remarks>
/// <para>
/// Safe from any system, parallel ones included: requests are queued under a lock, and results are
/// kept for every system to read the same. A request for an entity without a
/// <see cref="Rigidbody3D"/> by the next step, or for a static one, does nothing; forces and impulses
/// move only dynamic bodies.
/// </para>
/// <para>
/// The step runs alone, before the game's fixed systems, so a fixed system sees the contacts of that
/// step, and a frame system sees those of every step since the previous frame (none, one or several,
/// depending on the frame's length). Either way each contact is seen once, and all systems see the
/// same. A body that falls asleep at rest is still touching what it rests on, and still inside a
/// trigger it sleeps in.
/// </para>
/// <para>
/// Queries find colliders where the last step left them; an entity made or moved since is found where
/// the next step puts it. Without a layer mask a query covers every layer, and neither the layer
/// collision matrix nor ignored pairs apply. <see cref="Physics3DSettings.QueriesHitTriggers"/> sets
/// whether triggers are found. A ray or shape starting inside a collider hits it at distance zero, with
/// the normal pointing back along its direction, unless
/// <see cref="Physics3DSettings.QueriesStartInColliders"/> is off, in which case it ignores that
/// collider, so a ray down from a body's middle finds what is under it.
/// </para>
/// </remarks>
public sealed class Physics3D
{
    /// <summary>How far a ray or a shape asked to go as far as there is goes: 100 kilometers.</summary>
    private const float Furthest = 100_000f;

    private readonly object _lock = new();
    private readonly World _world;
    private readonly PhysicsWorld3D _physics;
    private readonly Func<long> _frame;
    private List<Command> _commands = [];
    private Contacts3D _step = Contacts3D.None;
    private Contacts3D _sinceFrame = Contacts3D.None;
    private long _sinceFrameStamp = -1;

    /// <summary>The service of <paramref name="physics"/>, in <paramref name="world"/>, its frames counted by <paramref name="frame"/>.</summary>
    internal Physics3D(World world, PhysicsWorld3D physics, Func<long> frame)
    {
        _world = world;
        _physics = physics;
        _frame = frame;
    }

    /// <summary>
    /// The bodies whose colliders began touching, each pair once however many colliders of theirs did,
    /// with the colliders that touched first, where, along which normal, how fast and how hard. A
    /// trigger touches nothing; two bodies that do not move - ground, a static or a kinematic body -
    /// never do.
    /// </summary>
    public IReadOnlyList<Collision3D> CollisionsEntered => Seen().CollisionsEntered;

    /// <summary>
    /// The bodies whose colliders stopped touching, the last pair of colliders of theirs parting:
    /// moved apart, or one taken away or no longer meeting the other's layer.
    /// </summary>
    public IReadOnlyList<Collision3D> CollisionsExited => Seen().CollisionsExited;

    /// <summary>
    /// The bodies that went into a trigger - a collider with Is Trigger ticked, named by its own entity
    /// whether it is a body's own or under one - each once however many colliders of theirs did, with
    /// the collider that went in first. A trigger finds what moves and what does not, but ground's
    /// finds no ground, and a body's trigger never finds that body.
    /// </summary>
    public IReadOnlyList<Trigger3D> TriggersEntered => Seen().TriggersEntered;

    /// <summary>The bodies that came out of a trigger: moved out, or it or they taken away.</summary>
    public IReadOnlyList<Trigger3D> TriggersExited => Seen().TriggersExited;

    /// <summary>
    /// The joints that broke, each held harder than its Break Force or Break Torque in a step, and taken
    /// off its entity as the fixed systems end, before the next step.
    /// </summary>
    public IReadOnlyList<JointBroken3D> JointsBroken => Seen().JointsBroken;

    /// <summary>
    /// The pairs of bodies whose colliders touch as the last step left them - those that began in it
    /// among them, and those asleep where they rest - each pair once, with a collider of each, a point,
    /// the normal and how fast they go against each other there: what is still touching, every step
    /// it is.
    /// </summary>
    public IReadOnlyList<Collision3D> CollisionsStaying => _physics.CollisionsStaying();

    /// <summary>The bodies inside a trigger as the last step left them, those that went in during it among them, each once a trigger.</summary>
    public IReadOnlyList<Trigger3D> TriggersStaying => _physics.TriggersStaying();

    /// <summary>
    /// The bodies <paramref name="entity"/> touches as the last step left it: for a body, or ground,
    /// those whose colliders touch its own, and the triggers it is inside; for a trigger, the bodies
    /// inside it.
    /// </summary>
    public ulong[] TouchingOf(ulong entity) => _physics.TouchingOf(entity);

    /// <summary>
    /// Whether the bodies <paramref name="a"/> and <paramref name="b"/> touch, or one is in the other's
    /// trigger, named by the trigger's own entity, as the last step left them.
    /// </summary>
    public bool IsTouching(ulong a, ulong b) => _physics.IsTouching(a, b);

    /// <summary>
    /// Has two entities - each a body, or one collider of one - not meet from the next step, or meet
    /// again: no touch between them, nor a push, nor a trigger's going in. How a thrown sword misses its
    /// thrower. Queries still find both. Kept until the game stops.
    /// </summary>
    /// <param name="a">One entity: a body, or a collider.</param>
    /// <param name="b">The other.</param>
    /// <param name="ignore">True for them not to meet, false for them to meet again.</param>
    public void IgnoreCollision(ulong a, ulong b, bool ignore = true) => _physics.Ignore(a, b, ignore);

    /// <summary>
    /// Makes a mesh of <paramref name="data"/>, as <see cref="World.CreateMesh"/> does, and hands Physics 3D
    /// its shape, worked out ahead (<see cref="MeshShape3D.Prepare"/>), in one call: a Mesh Collider 3D of
    /// the mesh meets it from the first step it asks, the step making nothing of it. Any thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The shape was handed over, or let go of, already.</exception>
    /// <exception cref="AbyssException">The data cannot describe a mesh; the shape is still the caller's.</exception>
    public MeshId CreateMesh(in MeshData data, MeshShape3D shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ObjectDisposedException.ThrowIf(shape.IsHandedOver, shape);
        lock (_physics.Handing)
        {
            MeshId mesh = _world.CreateMesh(in data);
            _physics.Hand(mesh.Value, 0, shape.Take());
            return mesh;
        }
    }

    /// <summary>
    /// Replaces a mesh made by code with <paramref name="data"/>, as <see cref="World.UpdateMesh"/> does, and
    /// hands Physics 3D its shape, worked out ahead (<see cref="MeshShape3D.Prepare"/>), in one call: a Mesh
    /// Collider 3D of the mesh meets the new shape from the next step, as the new data is drawn, the step
    /// making nothing of it. Any thread.
    /// </summary>
    /// <exception cref="InvalidOperationException">The shape was handed over, or let go of, already.</exception>
    /// <exception cref="AbyssException">The mesh is refused, as <see cref="World.UpdateMesh"/> says; the shape is still the caller's.</exception>
    public void UpdateMesh(MeshId mesh, in MeshData data, MeshShape3D shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ObjectDisposedException.ThrowIf(shape.IsHandedOver, shape);
        lock (_physics.Handing)
        {
            // The revision this replacement makes, as the one before it says: one made meanwhile by code
            // that handed no shape, on another thread, moves the mesh past it, and the step makes the shape
            // of whichever data the mesh has.
            uint was = _world.MeshRevision(mesh);
            _world.UpdateMesh(mesh, in data);
            _physics.Hand(mesh.Value, unchecked(was + 1), shape.Take());
        }
    }

    /// <summary>Whether two entities - bodies or colliders - are asked not to meet; see <see cref="IgnoreCollision"/>.</summary>
    public bool GetIgnoreCollision(ulong a, ulong b) => _physics.IsIgnored(a, b);

    /// <summary>Pushes a body with <paramref name="force"/>, in newtons, through its center of mass, for the next step: what a jet or wind does.</summary>
    public void AddForce(ulong entity, Vector3 force) => Queue(new Command(CommandKind.Force, entity, force, default, Quaternion.Identity));

    /// <summary>
    /// Pushes a body with <paramref name="force"/>, in newtons, at <paramref name="position"/> in world
    /// space, for the next step: off its center of mass, it turns it as well.
    /// </summary>
    public void AddForceAtPosition(ulong entity, Vector3 force, Vector3 position) => Queue(new Command(CommandKind.ForceAtPosition, entity, force, position, Quaternion.Identity));

    /// <summary>Gives a body <paramref name="impulse"/> at once, in newton-seconds, through its center of mass: what a jump or a hit does.</summary>
    public void AddImpulse(ulong entity, Vector3 impulse) => Queue(new Command(CommandKind.Impulse, entity, impulse, default, Quaternion.Identity));

    /// <summary>
    /// Gives a body <paramref name="impulse"/> at once, in newton-seconds, at <paramref name="position"/>
    /// in world space: a blow off its middle, which spins it.
    /// </summary>
    public void AddImpulseAtPosition(ulong entity, Vector3 impulse, Vector3 position) => Queue(new Command(CommandKind.ImpulseAtPosition, entity, impulse, position, Quaternion.Identity));

    /// <summary>Turns a body with <paramref name="torque"/>, in newton meters about each of the world's axes, for the next step.</summary>
    public void AddTorque(ulong entity, Vector3 torque) => Queue(new Command(CommandKind.Torque, entity, torque, default, Quaternion.Identity));

    /// <summary>Gives a body a turning <paramref name="impulse"/> at once, about each of the world's axes.</summary>
    public void AddAngularImpulse(ulong entity, Vector3 impulse) => Queue(new Command(CommandKind.AngularImpulse, entity, impulse, default, Quaternion.Identity));

    /// <summary>
    /// Moves a body to <paramref name="position"/> over the next step, where it stops, pushing what is in its
    /// way as it goes: how a kinematic platform or a door is moved, where setting its Transform would
    /// jump it there through what is between. Asked each step, it goes on.
    /// </summary>
    public void MovePosition(ulong entity, Vector3 position) => Queue(new Command(CommandKind.MovePosition, entity, position, default, Quaternion.Identity));

    /// <summary>
    /// Turns a body to <paramref name="rotation"/> over the next step, where it stops. With
    /// <see cref="MovePosition"/> in the same step, it is moved and turned at once.
    /// </summary>
    public void MoveRotation(ulong entity, Quaternion rotation) => Queue(new Command(CommandKind.MoveRotation, entity, default, default, rotation));

    /// <summary>
    /// What a ray from <paramref name="origin"/> along <paramref name="direction"/> hits first, within
    /// <paramref name="distance"/> meters, on <paramref name="layers"/>: null where it hits nothing.
    /// </summary>
    /// <param name="origin">Where the ray starts, in world space.</param>
    /// <param name="direction">Which way it goes, of any length; none hits nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can hit; every layer, left out.</param>
    public RaycastHit3D? Raycast(Vector3 origin, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        RaycastAsSeen(origin, direction, distance, layers, []);

    /// <summary>
    /// Every body a ray hits within <paramref name="distance"/> meters on <paramref name="layers"/>,
    /// the nearest first, each once where it is first hit.
    /// </summary>
    /// <inheritdoc cref="Raycast" path="/param"/>
    public RaycastHit3D[] RaycastAll(Vector3 origin, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        RaycastAllAsSeen(origin, direction, distance, layers, []);

    /// <summary>
    /// What a ball of <paramref name="radius"/> swept from <paramref name="origin"/> along
    /// <paramref name="direction"/> meets first, within <paramref name="distance"/> meters: the ball
    /// stops a hit's <see cref="RaycastHit3D.Distance"/> along, touching it there. Null where it meets
    /// nothing.
    /// </summary>
    /// <param name="origin">Where the ball's middle starts, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit3D? SphereCast(Vector3 origin, float radius, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        SphereCastAsSeen(origin, radius, direction, distance, layers, []);

    /// <summary>
    /// What a box of <paramref name="size"/>, turned by <paramref name="rotation"/>, swept from
    /// <paramref name="origin"/> along <paramref name="direction"/> meets first: as <see cref="SphereCast"/>.
    /// </summary>
    /// <param name="origin">Where the box's middle starts, in world space.</param>
    /// <param name="size">How wide, high and deep it is, in meters.</param>
    /// <param name="rotation">How it is turned.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit3D? BoxCast(Vector3 origin, Vector3 size, Quaternion rotation, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        BoxCastAsSeen(origin, size, rotation, direction, distance, layers, []);

    /// <summary>
    /// What a capsule of <paramref name="radius"/> and <paramref name="height"/> end to end, upright
    /// along its own Y as <paramref name="rotation"/> turns it, swept from <paramref name="origin"/>
    /// along <paramref name="direction"/> meets first: as <see cref="SphereCast"/>.
    /// </summary>
    /// <param name="origin">Where the capsule's middle starts, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="height">How long it is end to end, its round ends among it, as a Capsule Collider 3D's.</param>
    /// <param name="rotation">How it is turned from upright.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit3D? CapsuleCast(Vector3 origin, float radius, float height, Quaternion rotation, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        CapsuleCastAsSeen(origin, radius, height, rotation, direction, distance, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are at <paramref name="point"/>, each once.</summary>
    /// <param name="point">Where, in world space.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapPoint(Vector3 point, LayerMask? layers = null) => OverlapPointAsSeen(point, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a ball, each once.</summary>
    /// <param name="center">The ball's middle, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapSphere(Vector3 center, float radius, LayerMask? layers = null) => OverlapSphereAsSeen(center, radius, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a box, each once.</summary>
    /// <param name="center">The box's middle, in world space.</param>
    /// <param name="size">How wide, high and deep it is, in meters.</param>
    /// <param name="rotation">How it is turned; not at all, left out.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapBox(Vector3 center, Vector3 size, Quaternion? rotation = null, LayerMask? layers = null) => OverlapBoxAsSeen(center, size, rotation, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a capsule, each once.</summary>
    /// <param name="center">The capsule's middle, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="height">How long it is end to end, its round ends among it.</param>
    /// <param name="rotation">How it is turned from upright; not at all, left out.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapCapsule(Vector3 center, float radius, float height, Quaternion? rotation = null, LayerMask? layers = null) =>
        OverlapCapsuleAsSeen(center, radius, height, rotation, layers, []);

    /// <summary>
    /// The same queries as a player saw the world as they set their inputs for the step being taken: each entity the
    /// server's network says they saw elsewhere (<see cref="NetServer.SeenBy"/>), with every collider of its bodies, is
    /// found where they saw it, and the rest where it is. What a server checks a player's shot with, so it hits what was
    /// under their crosshair on their screen. The same as these queries where the game does not serve, and for a host's
    /// own player.
    /// </summary>
    /// <remarks>
    /// Nothing in the world moves: each query asks of each body where it was seen. Ask from a fixed system: a player's
    /// inputs say which moment of the server they saw, so a game whose controls cross as a component marked
    /// <see cref="NetInputAttribute"/> has one, and a game with none has none. The first query of a step for a player
    /// reaches the world, which a parallel slice may not: there, ask only for a player a system before it asked about.
    /// </remarks>
    /// <param name="player">Who.</param>
    public SeenPhysics3D AsSeenBy(NetPlayer player) => new(this, player);

    /// <summary>Where <paramref name="player"/> saw the server's entities, empty where nowhere else; see <see cref="NetServer.SeenBy"/>.</summary>
    internal ReadOnlySpan<NetSeen> SeenBy(NetPlayer player) => _world.Network.Server.SeenBy(player);

    internal RaycastHit3D? RaycastAsSeen(Vector3 origin, Vector3 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector3 translation) ? _physics.CastRay(origin, translation, Mask(layers), seen) : null;

    internal RaycastHit3D[] RaycastAllAsSeen(Vector3 origin, Vector3 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector3 translation) ? _physics.CastRayAll(origin, translation, Mask(layers), seen) : [];

    internal RaycastHit3D? SphereCastAsSeen(Vector3 origin, float radius, Vector3 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector3 translation)
            ? _physics.CastShape(Jolt.PartKind.Sphere, new Vector3(MathF.Abs(radius), 0f, 0f), origin, Quaternion.Identity, translation, Mask(layers), seen)
            : null;

    internal RaycastHit3D? BoxCastAsSeen(Vector3 origin, Vector3 size, Quaternion rotation, Vector3 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector3 translation)
            ? _physics.CastShape(Jolt.PartKind.Box, Vector3.Abs(size) / 2f, origin, Turn(rotation), translation, Mask(layers), seen)
            : null;

    internal RaycastHit3D? CapsuleCastAsSeen(Vector3 origin, float radius, float height, Quaternion rotation, Vector3 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector3 translation)
            ? _physics.CastShape(Jolt.PartKind.Capsule, Capsule(radius, height), origin, Turn(rotation), translation, Mask(layers), seen)
            : null;

    internal ulong[] OverlapPointAsSeen(Vector3 point, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap(3, default, point, Quaternion.Identity, Mask(layers), seen);

    internal ulong[] OverlapSphereAsSeen(Vector3 center, float radius, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap((int)Jolt.PartKind.Sphere, new Vector3(MathF.Abs(radius), 0f, 0f), center, Quaternion.Identity, Mask(layers), seen);

    internal ulong[] OverlapBoxAsSeen(Vector3 center, Vector3 size, Quaternion? rotation, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap((int)Jolt.PartKind.Box, Vector3.Abs(size) / 2f, center, Turn(rotation ?? Quaternion.Identity), Mask(layers), seen);

    internal ulong[] OverlapCapsuleAsSeen(Vector3 center, float radius, float height, Quaternion? rotation, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap((int)Jolt.PartKind.Capsule, Capsule(radius, height), center, Turn(rotation ?? Quaternion.Identity), Mask(layers), seen);

    /// <summary>The Jolt world and its bodies, which this asks of.</summary>
    internal PhysicsWorld3D Bodies => _physics;

    /// <summary>What was asked since the last step, in the order it was asked; the queue emptied.</summary>
    internal List<Command> Take()
    {
        lock (_lock)
        {
            List<Command> taken = _commands;
            _commands = [];
            return taken;
        }
    }

    /// <summary>
    /// What touched in the step just taken: what the fixed systems after it see, and what the frame's
    /// see with the other steps before it.
    /// </summary>
    internal void Stepped(Contacts3D step)
    {
        long frame = _frame();
        lock (_lock)
        {
            _step = step;
            _sinceFrame = frame == _sinceFrameStamp ? _sinceFrame.Then(step) : step;
            _sinceFrameStamp = frame;
        }
    }

    /// <summary>What a system asking now sees: in a fixed step, the step's; in a frame, the steps' since the frame before.</summary>
    private Contacts3D Seen()
    {
        bool inStep = _world.Time.InFixedStep;
        long frame = _frame();
        lock (_lock)
        {
            return inStep ? _step : frame == _sinceFrameStamp ? _sinceFrame : Contacts3D.None;
        }
    }

    private void Queue(Command command)
    {
        // A step run again asks nothing of the world: what it asked was done as it was first run.
        if (_world.Network.IsReplaying)
        {
            return;
        }

        lock (_lock)
        {
            _commands.Add(command);
        }
    }

    /// <summary>Which way and how far a query goes, as a translation: false for no direction or no distance.</summary>
    private static bool Along(Vector3 direction, float distance, out Vector3 translation)
    {
        float length = direction.Length();
        if (!(length > 0f) || !float.IsFinite(length) || !(distance > 0f))
        {
            translation = default;
            return false;
        }

        translation = direction / length * MathF.Min(distance, Furthest);
        return true;
    }

    private static LayerMask Mask(LayerMask? layers) => layers ?? LayerMask.Everything;

    /// <summary>A turn made a unit long; none for one that is not a turn at all.</summary>
    private static Quaternion Turn(Quaternion rotation) =>
        rotation.LengthSquared() is > 1e-12f and var squared && float.IsFinite(squared) ? Quaternion.Normalize(rotation) : Quaternion.Identity;

    /// <summary>A capsule's radius and half the length of its middle, from its radius and its height end to end.</summary>
    private static Vector3 Capsule(float radius, float height)
    {
        float round = MathF.Abs(radius);
        return new Vector3(round, MathF.Max((MathF.Abs(height) / 2f) - round, 0f), 0f);
    }

    /// <summary>What was asked of a body.</summary>
    internal enum CommandKind
    {
        Force,
        ForceAtPosition,
        Impulse,
        ImpulseAtPosition,
        Torque,
        AngularImpulse,
        MovePosition,
        MoveRotation,
    }

    /// <summary>One thing asked of a body: a vector, at a point, or a turn.</summary>
    internal readonly record struct Command(CommandKind Kind, ulong Entity, Vector3 Vector, Vector3 Point, Quaternion Rotation);
}
