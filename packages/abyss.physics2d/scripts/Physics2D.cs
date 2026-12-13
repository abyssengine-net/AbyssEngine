using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// Physics 2D as a game's code reaches it: <c>context.Services.Get&lt;Physics2D&gt;()</c>. Requests for a
/// body (a force, an impulse, a move) are applied at the next fixed step, before Box2D steps; a body's
/// velocities are its <see cref="Rigidbody2D"/>'s fields, set directly. Contacts, trigger events and
/// query results (rays, swept shapes, overlaps) describe the world as the last step left it.
/// </summary>
/// <remarks>
/// <para>
/// Safe from any system, parallel ones included: requests are queued under a lock, and results are
/// kept for every system to read the same. A request for an entity without a
/// <see cref="Rigidbody2D"/> by the next step does nothing.
/// </para>
/// <para>
/// The step runs alone, before the game's fixed systems, so a fixed system sees the contacts of that
/// step, and a frame system sees those of every step since the previous frame (none, one or several,
/// depending on the frame's length). Either way each contact is seen once, and all systems see the
/// same.
/// </para>
/// <para>
/// Queries find colliders where the last step left them; an entity made or moved since is found where
/// the next step puts it. Without a layer mask a query covers every layer, and the layer collision
/// matrix does not apply. <see cref="Physics2DSettings.QueriesHitTriggers"/> sets whether triggers are
/// found. A ray or shape starting inside a collider hits it at distance zero, with the normal pointing
/// back along its direction, unless <see cref="Physics2DSettings.QueriesStartInColliders"/> is off, in
/// which case it ignores that collider, so a ray down from a body's middle finds what is under it. A
/// swept shape stops within half a centimeter of what it meets: a box just short, a round shape just
/// into it, as Box2D sweeps them.
/// </para>
/// </remarks>
public sealed class Physics2D
{
    /// <summary>How far a ray or a shape asked to go as far as there is goes: Box2D's idea of huge, 100 kilometers.</summary>
    private const float Furthest = 100_000f;

    private readonly object _lock = new();
    private readonly World _world;
    private readonly PhysicsWorld2D _physics;
    private readonly Func<long> _frame;
    private List<Command> _commands = [];
    private Contacts _step = Contacts.None;
    private Contacts _sinceFrame = Contacts.None;
    private long _sinceFrameStamp = -1;

    /// <summary>The service of <paramref name="physics"/>, in <paramref name="world"/>, its frames counted by <paramref name="frame"/>.</summary>
    internal Physics2D(World world, PhysicsWorld2D physics, Func<long> frame)
    {
        _world = world;
        _physics = physics;
        _frame = frame;
    }

    /// <summary>
    /// The bodies whose colliders began touching, each pair once however many colliders of theirs
    /// did, with the colliders that touched first, where and along which normal. A body is an entity
    /// with a Rigidbody 2D, of its own colliders and those under it on no body nearer, or ground: a
    /// collider with no Rigidbody 2D at or above it. A trigger touches nothing; two bodies that are both
    /// ground - no Rigidbody 2D, or a static one - never do.
    /// </summary>
    public IReadOnlyList<Collision2D> CollisionsEntered => Seen().CollisionsEntered;

    /// <summary>
    /// The bodies whose colliders stopped touching, the last pair of colliders of theirs parting:
    /// moved apart, or one taken away or no longer meeting the other's layer.
    /// </summary>
    public IReadOnlyList<Collision2D> CollisionsExited => Seen().CollisionsExited;

    /// <summary>
    /// The bodies that went into a trigger - a collider with Is Trigger ticked, named by its own entity
    /// whether it is a body's own or under one - each once however many colliders of theirs did, with
    /// the collider that went in first. A trigger finds what moves and what does not, but ground in
    /// ground is nothing, and a body's trigger never finds that body.
    /// </summary>
    public IReadOnlyList<Trigger2D> TriggersEntered => Seen().TriggersEntered;

    /// <summary>The bodies that came out of a trigger: moved out, or it or they taken away.</summary>
    public IReadOnlyList<Trigger2D> TriggersExited => Seen().TriggersExited;

    /// <summary>
    /// The joints that broke, each held harder than its Break Force or Break Torque in a step, and taken
    /// off its entity as the step ended: seen as what touched is.
    /// </summary>
    public IReadOnlyList<JointBroken2D> JointsBroken => Seen().JointsBroken;

    /// <summary>
    /// The pairs of bodies whose colliders touch as the last step left them - those that began in it
    /// among them - each pair once, with a collider of each, a point, the normal and how fast they go
    /// against each other there: what is still touching, every step it is.
    /// </summary>
    public IReadOnlyList<Collision2D> CollisionsStaying => _physics.CollisionsStaying();

    /// <summary>The bodies inside a trigger as the last step left them, those that went in during it among them, each once a trigger.</summary>
    public IReadOnlyList<Trigger2D> TriggersStaying => _physics.TriggersStaying();

    /// <summary>
    /// The bodies <paramref name="entity"/> touches as the last step left it: for a body, or ground,
    /// those whose colliders touch its own, and the triggers it is inside; for a trigger, the bodies
    /// inside it.
    /// </summary>
    public ulong[] TouchingOf(ulong entity) => _physics.TouchingOf(entity);

    /// <summary>
    /// Has two entities - each a body, or one collider of one - not meet from the next step, or meet
    /// again: no touch between them, nor a push, nor a trigger's going in, and a character's move passes
    /// through. How a character drops down through a one-way platform, and a sword thrown misses its
    /// thrower. Queries still find both. Kept until the game stops.
    /// </summary>
    /// <param name="a">One entity: a body, or a collider.</param>
    /// <param name="b">The other.</param>
    /// <param name="ignore">True for them not to meet, false for them to meet again.</param>
    public void IgnoreCollision(ulong a, ulong b, bool ignore = true) => _physics.Ignore(a, b, ignore);

    /// <summary>Whether two entities - bodies or colliders - are asked not to meet; see <see cref="IgnoreCollision"/>.</summary>
    public bool GetIgnoreCollision(ulong a, ulong b) => _physics.IsIgnored(a, b);

    /// <summary>Pushes a body with <paramref name="force"/>, in newtons, for the next step: what a jet or wind does.</summary>
    public void AddForce(ulong entity, Vector2 force) => Queue(new Command(CommandKind.Force, entity, force, 0f));

    /// <summary>Gives a body <paramref name="impulse"/> at once, in newton-seconds: what a jump or a hit does.</summary>
    public void AddImpulse(ulong entity, Vector2 impulse) => Queue(new Command(CommandKind.Impulse, entity, impulse, 0f));

    /// <summary>Turns a body with <paramref name="torque"/> for the next step, anticlockwise.</summary>
    public void AddTorque(ulong entity, float torque) => Queue(new Command(CommandKind.Torque, entity, default, torque));

    /// <summary>Gives a body a turning <paramref name="impulse"/> at once, anticlockwise.</summary>
    public void AddAngularImpulse(ulong entity, float impulse) => Queue(new Command(CommandKind.AngularImpulse, entity, default, impulse));

    /// <summary>
    /// Moves a body to <paramref name="position"/> over the next step, where it stops, pushing what is in its
    /// way as it goes: how a kinematic platform or a character is moved, where setting its Transform
    /// would jump it there through what is between. Asked each step, it goes on.
    /// </summary>
    public void MovePosition(ulong entity, Vector2 position) => Queue(new Command(CommandKind.MovePosition, entity, position, 0f));

    /// <summary>
    /// Turns a body to <paramref name="degrees"/>, anticlockwise, over the next step, where it stops: by
    /// 45 degrees at most, as far as Box2D turns a body in a step. With <see cref="MovePosition"/> in the
    /// same step, it is moved and turned at once.
    /// </summary>
    public void MoveRotation(ulong entity, float degrees) => Queue(new Command(CommandKind.MoveRotation, entity, default, degrees));

    /// <summary>
    /// Whether the bodies <paramref name="a"/> and <paramref name="b"/> touch, or one is in the other's
    /// trigger, named by the trigger's own entity, as the last step left them: what a game asks of two
    /// it knows, between the enter and the exit.
    /// </summary>
    public bool IsTouching(ulong a, ulong b) => _physics.IsTouching(a, b);

    /// <summary>
    /// What a ray from <paramref name="origin"/> along <paramref name="direction"/> hits first, within
    /// <paramref name="distance"/> meters, on <paramref name="layers"/>: null where it hits nothing.
    /// </summary>
    /// <param name="origin">Where the ray starts, in world space.</param>
    /// <param name="direction">Which way it goes, of any length; none hits nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can hit; every layer, left out.</param>
    public RaycastHit2D? Raycast(Vector2 origin, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        RaycastAsSeen(origin, direction, distance, layers, []);

    /// <summary>
    /// Every body a ray hits within <paramref name="distance"/> meters on <paramref name="layers"/>,
    /// the nearest first, each once where it is first hit.
    /// </summary>
    /// <inheritdoc cref="Raycast" path="/param"/>
    public RaycastHit2D[] RaycastAll(Vector2 origin, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        RaycastAllAsSeen(origin, direction, distance, layers, []);

    /// <summary>
    /// What a circle of <paramref name="radius"/> swept from <paramref name="origin"/> along
    /// <paramref name="direction"/> meets first, within <paramref name="distance"/> meters: the
    /// circle stops a hit's <see cref="RaycastHit2D.Distance"/> along, touching it there. Null where it
    /// meets nothing.
    /// </summary>
    /// <param name="origin">Where the circle's middle starts, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit2D? CircleCast(Vector2 origin, float radius, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        CircleCastAsSeen(origin, radius, direction, distance, layers, []);

    /// <summary>
    /// What a box of <paramref name="size"/>, turned <paramref name="angle"/> degrees anticlockwise,
    /// swept from <paramref name="origin"/> along <paramref name="direction"/> meets first: as
    /// <see cref="CircleCast"/>.
    /// </summary>
    /// <param name="origin">Where the box's middle starts, in world space.</param>
    /// <param name="size">How wide and high it is, in meters.</param>
    /// <param name="angle">How far it is turned, in degrees anticlockwise.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit2D? BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        BoxCastAsSeen(origin, size, angle, direction, distance, layers, []);

    /// <summary>
    /// What a capsule of <paramref name="size"/>, its length along <paramref name="capsuleDirection"/>
    /// and turned <paramref name="angle"/> degrees anticlockwise, swept from <paramref name="origin"/>
    /// along <paramref name="direction"/> meets first: as <see cref="CircleCast"/>.
    /// </summary>
    /// <param name="origin">Where the capsule's middle starts, in world space.</param>
    /// <param name="size">How wide and high it is, in meters, its rounded ends among it, as a Capsule Collider 2D's.</param>
    /// <param name="capsuleDirection">Which way it is long, as a Capsule Collider 2D's.</param>
    /// <param name="angle">How far it is turned, in degrees anticlockwise.</param>
    /// <param name="direction">Which way it goes, of any length; none meets nothing.</param>
    /// <param name="distance">How far it goes, in meters; as far as there is, left out.</param>
    /// <param name="layers">The layers whose colliders it can meet; every layer, left out.</param>
    public RaycastHit2D? CapsuleCast(Vector2 origin, Vector2 size, CapsuleDirection2D capsuleDirection, float angle, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        CapsuleCastAsSeen(origin, size, capsuleDirection, angle, direction, distance, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are at <paramref name="point"/>, each once.</summary>
    /// <param name="point">Where, in world space.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapPoint(Vector2 point, LayerMask? layers = null) => OverlapPointAsSeen(point, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a circle, each once.</summary>
    /// <param name="center">The circle's middle, in world space.</param>
    /// <param name="radius">Its radius, in meters.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapCircle(Vector2 center, float radius, LayerMask? layers = null) => OverlapCircleAsSeen(center, radius, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a box, each once.</summary>
    /// <param name="center">The box's middle, in world space.</param>
    /// <param name="size">How wide and high it is, in meters.</param>
    /// <param name="angle">How far it is turned, in degrees anticlockwise.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapBox(Vector2 center, Vector2 size, float angle = 0f, LayerMask? layers = null) => OverlapBoxAsSeen(center, size, angle, layers, []);

    /// <summary>The bodies whose colliders on <paramref name="layers"/> are in or touch a capsule, each once.</summary>
    /// <param name="center">The capsule's middle, in world space.</param>
    /// <param name="size">How wide and high it is, in meters, its rounded ends among it, as a Capsule Collider 2D's.</param>
    /// <param name="capsuleDirection">Which way it is long, as a Capsule Collider 2D's.</param>
    /// <param name="angle">How far it is turned, in degrees anticlockwise.</param>
    /// <param name="layers">The layers whose colliders are found; every layer, left out.</param>
    public ulong[] OverlapCapsule(Vector2 center, Vector2 size, CapsuleDirection2D capsuleDirection, float angle = 0f, LayerMask? layers = null) =>
        OverlapCapsuleAsSeen(center, size, capsuleDirection, angle, layers, []);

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
    public SeenPhysics2D AsSeenBy(NetPlayer player) => new(this, player);

    /// <summary>Where <paramref name="player"/> saw the server's entities, empty where nowhere else; see <see cref="NetServer.SeenBy"/>.</summary>
    internal ReadOnlySpan<NetSeen> SeenBy(NetPlayer player) => _world.Network.Server.SeenBy(player);

    internal RaycastHit2D? RaycastAsSeen(Vector2 origin, Vector2 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector2 translation) ? _physics.CastRay(origin, translation, Mask(layers), seen) : null;

    internal RaycastHit2D[] RaycastAllAsSeen(Vector2 origin, Vector2 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector2 translation) ? _physics.CastRayAll(origin, translation, Mask(layers), seen) : [];

    internal RaycastHit2D? CircleCastAsSeen(Vector2 origin, float radius, Vector2 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector2 translation) ? _physics.CastShape([origin], MathF.Abs(radius), translation, Mask(layers), seen) : null;

    internal RaycastHit2D? BoxCastAsSeen(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        Along(direction, distance, out Vector2 translation) ? _physics.CastShape(Corners(origin, size, angle), 0f, translation, Mask(layers), seen) : null;

    internal RaycastHit2D? CapsuleCastAsSeen(Vector2 origin, Vector2 size, CapsuleDirection2D capsuleDirection, float angle, Vector2 direction, float distance, LayerMask? layers, ReadOnlySpan<NetSeen> seen)
    {
        if (!Along(direction, distance, out Vector2 translation))
        {
            return null;
        }

        (Vector2[] middles, float radius) = Capsule(origin, size, capsuleDirection, angle);
        return _physics.CastShape(middles, radius, translation, Mask(layers), seen);
    }

    internal ulong[] OverlapPointAsSeen(Vector2 point, LayerMask? layers, ReadOnlySpan<NetSeen> seen) => _physics.Overlap([point], 0f, Mask(layers), seen);

    internal ulong[] OverlapCircleAsSeen(Vector2 center, float radius, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap([center], MathF.Abs(radius), Mask(layers), seen);

    internal ulong[] OverlapBoxAsSeen(Vector2 center, Vector2 size, float angle, LayerMask? layers, ReadOnlySpan<NetSeen> seen) =>
        _physics.Overlap(Corners(center, size, angle), 0f, Mask(layers), seen);

    internal ulong[] OverlapCapsuleAsSeen(Vector2 center, Vector2 size, CapsuleDirection2D capsuleDirection, float angle, LayerMask? layers, ReadOnlySpan<NetSeen> seen)
    {
        (Vector2[] middles, float radius) = Capsule(center, size, capsuleDirection, angle);
        return _physics.Overlap(middles, radius, Mask(layers), seen);
    }

    /// <summary>The Box2D world and its bodies, which this asks of.</summary>
    internal PhysicsWorld2D Bodies => _physics;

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
    internal void Stepped(Contacts step)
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
    private Contacts Seen()
    {
        bool inStep = _world.Time.InFixedStep;
        long frame = _frame();
        lock (_lock)
        {
            return inStep ? _step : frame == _sinceFrameStamp ? _sinceFrame : Contacts.None;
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

    /// <summary>
    /// Which way and how far a query goes, as a translation: false for no direction or no distance.
    /// </summary>
    private static bool Along(Vector2 direction, float distance, out Vector2 translation)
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

    /// <summary>A box's four corners in world space, its middle and size, turned.</summary>
    private static Vector2[] Corners(Vector2 center, Vector2 size, float angle)
    {
        Vector2 half = Vector2.Abs(size) / 2f;
        float radians = angle * (MathF.PI / 180f);
        (float sin, float cos) = MathF.SinCos(radians);
        Vector2 across = new Vector2(cos, sin) * half.X;
        Vector2 up = new Vector2(-sin, cos) * half.Y;
        return [center - across - up, center + across - up, center + across + up, center - across + up];
    }

    /// <summary>A capsule's two middles in world space and its radius, as a Capsule Collider 2D of that size is made: a circle where it is no longer than it is wide.</summary>
    private static (Vector2[] Middles, float Radius) Capsule(Vector2 center, Vector2 size, CapsuleDirection2D direction, float angle)
    {
        float width = MathF.Abs(size.X);
        float height = MathF.Abs(size.Y);
        bool upright = direction == CapsuleDirection2D.Vertical;
        float radius = (upright ? width : height) / 2f;
        float reach = MathF.Max(((upright ? height : width) / 2f) - radius, 0f);
        if (reach <= 0.0001f)
        {
            return ([center], radius);
        }

        (float sin, float cos) = MathF.SinCos(angle * (MathF.PI / 180f));
        Vector2 along = (upright ? new Vector2(-sin, cos) : new Vector2(cos, sin)) * reach;
        return ([center - along, center + along], radius);
    }

    /// <summary>What was asked of a body.</summary>
    internal enum CommandKind
    {
        Force,
        Impulse,
        Torque,
        AngularImpulse,
        MovePosition,
        MoveRotation,
    }

    /// <summary>One thing asked of a body: a vector, or an amount.</summary>
    internal readonly record struct Command(CommandKind Kind, ulong Entity, Vector2 Vector, float Amount);
}

/// <summary>What touched, what went into triggers and what joints broke, in a step or in the steps of a frame.</summary>
internal sealed record Contacts(Collision2D[] CollisionsEntered, Collision2D[] CollisionsExited, Trigger2D[] TriggersEntered, Trigger2D[] TriggersExited)
{
    /// <summary>Nothing touched.</summary>
    public static Contacts None { get; } = new([], [], [], []);

    /// <summary>The joints that broke.</summary>
    public JointBroken2D[] JointsBroken { get; init; } = [];

    /// <summary>Whether nothing touched and nothing broke.</summary>
    public bool IsEmpty => CollisionsEntered.Length == 0 && CollisionsExited.Length == 0 && TriggersEntered.Length == 0 && TriggersExited.Length == 0 && JointsBroken.Length == 0;

    /// <summary>These, and then what touched in <paramref name="next"/>.</summary>
    public Contacts Then(Contacts next) =>
        next.IsEmpty ? this
        : IsEmpty ? next
        : new([.. CollisionsEntered, .. next.CollisionsEntered], [.. CollisionsExited, .. next.CollisionsExited], [.. TriggersEntered, .. next.TriggersEntered], [.. TriggersExited, .. next.TriggersExited])
        {
            JointsBroken = [.. JointsBroken, .. next.JointsBroken],
        };
}
