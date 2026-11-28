using System.Numerics;

namespace Abyss.Physics3D;

/// <summary>
/// Two bodies whose colliders began, stopped or go on touching: <see cref="Physics3D.CollisionsEntered"/>,
/// <see cref="Physics3D.CollisionsExited"/> and <see cref="Physics3D.CollisionsStaying"/>. A body is an
/// entity with a Rigidbody 3D and the colliders on it and under it, or ground: an entity with colliders
/// and no Rigidbody 3D at or above it. Which is <see cref="A"/> and which <see cref="B"/> says nothing;
/// <see cref="Other"/> and <see cref="NormalToward"/> ask from one side.
/// </summary>
/// <param name="A">One of the two bodies.</param>
/// <param name="B">The other.</param>
/// <param name="ColliderA">The entity of <paramref name="A"/>'s collider that touched first, or parted last: <paramref name="A"/> itself, or one under it.</param>
/// <param name="ColliderB">The entity of <paramref name="B"/>'s collider that touched first, or parted last.</param>
/// <param name="Point">Where they met, in world space: the middle of their contact points. Zero where they parted.</param>
/// <param name="Normal">The direction from <paramref name="A"/> into <paramref name="B"/> they met along, a unit long. Zero where they parted.</param>
public readonly record struct Collision3D(ulong A, ulong B, ulong ColliderA, ulong ColliderB, Vector3 Point, Vector3 Normal)
{
    /// <summary>
    /// How fast <see cref="B"/> went against <see cref="A"/> where they met, in meters a second: its
    /// velocity there less A's, as they went into the step that began it; for a pair touching now, as
    /// they go now. Zero where they parted.
    /// </summary>
    public Vector3 RelativeVelocity { get; init; }

    /// <summary>
    /// How hard they hit, as the impulse <see cref="B"/> was given, in newton-seconds: along the normal
    /// and, where they slid, across it - A was given as much the other way. Unlike the relative
    /// velocity it counts their masses, so a crate hitting hard counts for more than a pebble as fast:
    /// an impact sound's loudness, a fall's damage. Worked out as they began touching, from their
    /// velocities and their contact, before anything else touching either; zero where they parted, and
    /// for a pair in <see cref="Physics3D.CollisionsStaying"/>.
    /// </summary>
    public Vector3 Impulse { get; init; }

    /// <summary>Whether <paramref name="entity"/> is one of the two bodies, or one of the two colliders.</summary>
    public bool Involves(ulong entity) => A == entity || B == entity || ColliderA == entity || ColliderB == entity;

    /// <summary>What <paramref name="entity"/> - a body, or its collider - touched: the other body.</summary>
    public ulong Other(ulong entity) => IsA(entity) ? B : A;

    /// <summary>The collider of the other body that <paramref name="entity"/> - a body, or its collider - touched.</summary>
    public ulong OtherCollider(ulong entity) => IsA(entity) ? ColliderB : ColliderA;

    /// <summary>
    /// The normal of the surface <paramref name="entity"/> - a body, or its collider - met, pointing
    /// out of the other into it: up, for something landing on the ground.
    /// </summary>
    public Vector3 NormalToward(ulong entity) => IsA(entity) ? -Normal : Normal;

    private bool IsA(ulong entity) => entity == A || entity == ColliderA;
}

/// <summary>
/// A body that went into, came out of or is inside a trigger: <see cref="Physics3D.TriggersEntered"/>,
/// <see cref="Physics3D.TriggersExited"/> and <see cref="Physics3D.TriggersStaying"/>.
/// </summary>
/// <param name="Trigger">The entity of the trigger: a collider with Is Trigger ticked, on a body or under one, or ground.</param>
/// <param name="Other">The body that went in or came out: an entity with a Rigidbody 3D, or ground.</param>
/// <param name="OtherCollider">The entity of its collider that went in first, or came out last: <paramref name="Other"/> itself, or one under it.</param>
public readonly record struct Trigger3D(ulong Trigger, ulong Other, ulong OtherCollider)
{
    /// <summary>Whether <paramref name="entity"/> is the trigger, or the body or the collider that went in.</summary>
    public bool Involves(ulong entity) => Trigger == entity || Other == entity || OtherCollider == entity;
}

/// <summary>What a ray or a swept shape hit first: see <see cref="Physics3D.Raycast"/>.</summary>
/// <param name="Entity">The body whose collider it hit: an entity with a Rigidbody 3D, or ground.</param>
/// <param name="Collider">The entity of the collider it hit: <paramref name="Entity"/> itself, or one under it.</param>
/// <param name="Point">Where, in world space.</param>
/// <param name="Normal">The normal of the surface there, a unit long, pointing out of it toward where the ray came from.</param>
/// <param name="Distance">How far it went to get there, in meters.</param>
public readonly record struct RaycastHit3D(ulong Entity, ulong Collider, Vector3 Point, Vector3 Normal, float Distance);

/// <summary>
/// A joint that broke, held harder than its Break Force or Break Torque in a step, and taken off its
/// entity: see <see cref="Physics3D.JointsBroken"/>.
/// </summary>
/// <param name="Entity">The entity the joint was on.</param>
/// <param name="Joint">Which joint it was.</param>
/// <param name="ConnectedBody">The other body it held, or 0 where it held the world.</param>
/// <param name="Force">The force it held with as it broke, in newtons.</param>
/// <param name="Torque">The torque it held with as it broke, in newton meters.</param>
public readonly record struct JointBroken3D(ulong Entity, Joint3DKind Joint, ulong ConnectedBody, float Force, float Torque);

/// <summary>What touched, what went into triggers and what joints broke, in a step or in the steps of a frame.</summary>
internal sealed record Contacts3D(Collision3D[] CollisionsEntered, Collision3D[] CollisionsExited, Trigger3D[] TriggersEntered, Trigger3D[] TriggersExited)
{
    /// <summary>Nothing touched.</summary>
    public static Contacts3D None { get; } = new([], [], [], []);

    /// <summary>The joints that broke.</summary>
    public JointBroken3D[] JointsBroken { get; init; } = [];

    /// <summary>Whether nothing touched and nothing broke.</summary>
    public bool IsEmpty => CollisionsEntered.Length == 0 && CollisionsExited.Length == 0 && TriggersEntered.Length == 0 && TriggersExited.Length == 0 && JointsBroken.Length == 0;

    /// <summary>These, and then what touched and broke in <paramref name="next"/>.</summary>
    public Contacts3D Then(Contacts3D next) =>
        next.IsEmpty ? this
        : IsEmpty ? next
        : new([.. CollisionsEntered, .. next.CollisionsEntered], [.. CollisionsExited, .. next.CollisionsExited], [.. TriggersEntered, .. next.TriggersEntered], [.. TriggersExited, .. next.TriggersExited])
        {
            JointsBroken = [.. JointsBroken, .. next.JointsBroken],
        };
}
