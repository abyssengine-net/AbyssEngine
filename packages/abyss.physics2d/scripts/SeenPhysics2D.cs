using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// Physics 2D's queries as a player saw the world as they set their inputs for the step being taken:
/// <see cref="Physics2D.AsSeenBy"/>. Each entity the player saw elsewhere is found where they saw it, every collider of
/// its bodies with it; the rest where it is.
/// </summary>
public readonly struct SeenPhysics2D
{
    private readonly Physics2D _physics;

    internal SeenPhysics2D(Physics2D physics, NetPlayer player)
    {
        _physics = physics;
        Player = player;
    }

    /// <summary>Whose screen the queries ask of.</summary>
    public NetPlayer Player { get; }

    /// <inheritdoc cref="Physics2D.Raycast"/>
    public RaycastHit2D? Raycast(Vector2 origin, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.RaycastAsSeen(origin, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.RaycastAll"/>
    public RaycastHit2D[] RaycastAll(Vector2 origin, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.RaycastAllAsSeen(origin, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.CircleCast"/>
    public RaycastHit2D? CircleCast(Vector2 origin, float radius, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.CircleCastAsSeen(origin, radius, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.BoxCast"/>
    public RaycastHit2D? BoxCast(Vector2 origin, Vector2 size, float angle, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.BoxCastAsSeen(origin, size, angle, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.CapsuleCast"/>
    public RaycastHit2D? CapsuleCast(Vector2 origin, Vector2 size, CapsuleDirection2D capsuleDirection, float angle, Vector2 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.CapsuleCastAsSeen(origin, size, capsuleDirection, angle, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.OverlapPoint"/>
    public ulong[] OverlapPoint(Vector2 point, LayerMask? layers = null) => _physics.OverlapPointAsSeen(point, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.OverlapCircle"/>
    public ulong[] OverlapCircle(Vector2 center, float radius, LayerMask? layers = null) =>
        _physics.OverlapCircleAsSeen(center, radius, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.OverlapBox"/>
    public ulong[] OverlapBox(Vector2 center, Vector2 size, float angle = 0f, LayerMask? layers = null) =>
        _physics.OverlapBoxAsSeen(center, size, angle, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics2D.OverlapCapsule"/>
    public ulong[] OverlapCapsule(Vector2 center, Vector2 size, CapsuleDirection2D capsuleDirection, float angle = 0f, LayerMask? layers = null) =>
        _physics.OverlapCapsuleAsSeen(center, size, capsuleDirection, angle, layers, _physics.SeenBy(Player));
}
