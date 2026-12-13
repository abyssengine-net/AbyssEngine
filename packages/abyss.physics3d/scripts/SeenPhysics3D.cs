using System.Numerics;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// Physics 3D's queries as a player saw the world as they set their inputs for the step being taken:
/// <see cref="Physics3D.AsSeenBy"/>. Each entity the player saw elsewhere is found where they saw it, every collider of
/// its bodies with it; the rest where it is.
/// </summary>
public readonly struct SeenPhysics3D
{
    private readonly Physics3D _physics;

    internal SeenPhysics3D(Physics3D physics, NetPlayer player)
    {
        _physics = physics;
        Player = player;
    }

    /// <summary>Whose screen the queries ask of.</summary>
    public NetPlayer Player { get; }

    /// <inheritdoc cref="Physics3D.Raycast"/>
    public RaycastHit3D? Raycast(Vector3 origin, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.RaycastAsSeen(origin, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.RaycastAll"/>
    public RaycastHit3D[] RaycastAll(Vector3 origin, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.RaycastAllAsSeen(origin, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.SphereCast"/>
    public RaycastHit3D? SphereCast(Vector3 origin, float radius, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.SphereCastAsSeen(origin, radius, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.BoxCast"/>
    public RaycastHit3D? BoxCast(Vector3 origin, Vector3 size, Quaternion rotation, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.BoxCastAsSeen(origin, size, rotation, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.CapsuleCast"/>
    public RaycastHit3D? CapsuleCast(Vector3 origin, float radius, float height, Quaternion rotation, Vector3 direction, float distance = float.PositiveInfinity, LayerMask? layers = null) =>
        _physics.CapsuleCastAsSeen(origin, radius, height, rotation, direction, distance, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.OverlapPoint"/>
    public ulong[] OverlapPoint(Vector3 point, LayerMask? layers = null) => _physics.OverlapPointAsSeen(point, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.OverlapSphere"/>
    public ulong[] OverlapSphere(Vector3 center, float radius, LayerMask? layers = null) =>
        _physics.OverlapSphereAsSeen(center, radius, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.OverlapBox"/>
    public ulong[] OverlapBox(Vector3 center, Vector3 size, Quaternion? rotation = null, LayerMask? layers = null) =>
        _physics.OverlapBoxAsSeen(center, size, rotation, layers, _physics.SeenBy(Player));

    /// <inheritdoc cref="Physics3D.OverlapCapsule"/>
    public ulong[] OverlapCapsule(Vector3 center, float radius, float height, Quaternion? rotation = null, LayerMask? layers = null) =>
        _physics.OverlapCapsuleAsSeen(center, radius, height, rotation, layers, _physics.SeenBy(Player));
}
