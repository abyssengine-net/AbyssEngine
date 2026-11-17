using System.Numerics;

namespace Abyss.Physics2D;

/// <summary>
/// Two bodies whose colliders began or stopped touching: <see cref="Physics2D.CollisionsEntered"/> and
/// <see cref="Physics2D.CollisionsExited"/>. A body is an entity with a Rigidbody 2D and the colliders
/// on it and under it, or ground: an entity with colliders and no Rigidbody 2D at or above it. Which
/// is <see cref="A"/> and which <see cref="B"/> says nothing; <see cref="Other"/> and
/// <see cref="NormalToward"/> ask from one side.
/// </summary>
/// <param name="A">One of the two bodies.</param>
/// <param name="B">The other.</param>
/// <param name="ColliderA">The entity of <paramref name="A"/>'s collider that touched first, or parted last: <paramref name="A"/> itself, or one under it.</param>
/// <param name="ColliderB">The entity of <paramref name="B"/>'s collider that touched first, or parted last.</param>
/// <param name="Point">Where they met, in world space: the middle of their contact points. Zero where they parted.</param>
/// <param name="Normal">The direction from <paramref name="A"/> into <paramref name="B"/> they met along, a unit long. Zero where they parted.</param>
public readonly record struct Collision2D(ulong A, ulong B, ulong ColliderA, ulong ColliderB, Vector2 Point, Vector2 Normal)
{
    /// <summary>
    /// How fast <see cref="B"/> went against <see cref="A"/> where they met, in meters a second: its
    /// velocity there less A's, as they went into the step that began it; for a pair touching now, as
    /// they go now. Its length is how hard they hit: an impact sound's loudness, a fall's damage. Zero
    /// where they parted.
    /// </summary>
    public Vector2 RelativeVelocity { get; init; }

    /// <summary>Whether <paramref name="entity"/> is one of the two bodies, or one of the two colliders.</summary>
    public bool Involves(ulong entity) => A == entity || B == entity || ColliderA == entity || ColliderB == entity;

    /// <summary>What <paramref name="entity"/> — a body, or its collider — touched: the other body.</summary>
    public ulong Other(ulong entity) => IsA(entity) ? B : A;

    /// <summary>The collider of the other body that <paramref name="entity"/> — a body, or its collider — touched.</summary>
    public ulong OtherCollider(ulong entity) => IsA(entity) ? ColliderB : ColliderA;

    /// <summary>
    /// The normal of the surface <paramref name="entity"/> — a body, or its collider — met, pointing
    /// out of the other into it: up, for something landing on the ground.
    /// </summary>
    public Vector2 NormalToward(ulong entity) => IsA(entity) ? -Normal : Normal;

    private bool IsA(ulong entity) => entity == A || entity == ColliderA;
}

/// <summary>
/// A body that went into or came out of a trigger: <see cref="Physics2D.TriggersEntered"/> and
/// <see cref="Physics2D.TriggersExited"/>.
/// </summary>
/// <param name="Trigger">The entity of the trigger: a collider with Is Trigger ticked, on a body or under one.</param>
/// <param name="Other">The body that went in or came out: an entity with a Rigidbody 2D, or ground.</param>
/// <param name="OtherCollider">The entity of its collider that went in first, or came out last: <paramref name="Other"/> itself, or one under it.</param>
public readonly record struct Trigger2D(ulong Trigger, ulong Other, ulong OtherCollider)
{
    /// <summary>Whether <paramref name="entity"/> is the trigger, or the body or the collider that went in.</summary>
    public bool Involves(ulong entity) => Trigger == entity || Other == entity || OtherCollider == entity;
}

/// <summary>What a ray or a swept shape hit first: see <see cref="Physics2D.Raycast"/>.</summary>
/// <param name="Entity">The body whose collider it hit: an entity with a Rigidbody 2D, or ground.</param>
/// <param name="Collider">The entity of the collider it hit: <paramref name="Entity"/> itself, or one under it.</param>
/// <param name="Point">Where, in world space.</param>
/// <param name="Normal">The normal of the surface there, a unit long, pointing out of it toward where the ray came from.</param>
/// <param name="Distance">How far it went to get there, in meters.</param>
public readonly record struct RaycastHit2D(ulong Entity, ulong Collider, Vector2 Point, Vector2 Normal, float Distance);

/// <summary>
/// A joint that broke, held harder than its Break Force or Break Torque in a step, and taken off its
/// entity: see <see cref="Physics2D.JointsBroken"/>.
/// </summary>
/// <param name="Entity">The entity the joint was on.</param>
/// <param name="Joint">Which joint it was.</param>
/// <param name="ConnectedBody">The other body it held, or 0 where it held a point in the world.</param>
/// <param name="Force">The force it held with as it broke, in newtons.</param>
/// <param name="Torque">The torque it held with as it broke, in newton meters.</param>
public readonly record struct JointBroken2D(ulong Entity, Joint2DKind Joint, ulong ConnectedBody, float Force, float Torque);
