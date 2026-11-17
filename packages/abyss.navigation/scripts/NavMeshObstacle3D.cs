using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>The shape of a <see cref="NavMeshObstacle3D"/>.</summary>
public enum NavMeshObstacleShape3D
{
    /// <summary>A box, turned about the up axis as its entity is.</summary>
    Box,

    /// <summary>An upright cylinder.</summary>
    Cylinder,
}

/// <summary>
/// Something agents go around while the game plays: a crate pushed into a doorway, a door that
/// closes, a car that parks. While it moves, the <see cref="NavMeshAgent3D"/>s near it steer around it
/// as they steer around each other; with <see cref="Carve"/> it is cut out of the navmesh once it has
/// stood still for <see cref="TimeToStationary"/>, so paths are planned around it, and a doorway it
/// blocks is no way through.
/// </summary>
/// <remarks>
/// Its shape is where its entity's GlobalTransform puts it, scaled as the entity is; a box turns with
/// the entity about the up axis alone, as the navmesh is cut from above.
/// </remarks>
[AbyssComponent(Page = "manual/navigation/obstacles#nav-mesh-obstacle-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshObstacle3D
{
    /// <summary>Its shape.</summary>
    [Tooltip("A box, turned as its entity is about the up axis, or an upright cylinder.")]
    public NavMeshObstacleShape3D Shape = NavMeshObstacleShape3D.Box;

    /// <summary>Its middle, from its entity's, in the entity's units.</summary>
    [Tooltip("Its middle, from its entity's, in the entity's units.")]
    public Vector3 Center;

    /// <summary>A box's size each way, in the entity's units.</summary>
    [Tooltip("The box's size each way, in the entity's units.")]
    public Vector3 Size = Vector3.One;

    /// <summary>A cylinder's radius, in the entity's units.</summary>
    [Tooltip("The cylinder's radius, in the entity's units.")]
    public float Radius = 0.5f;

    /// <summary>A cylinder's height, in the entity's units.</summary>
    [Tooltip("The cylinder's height, in the entity's units.")]
    public float Height = 2f;

    /// <summary>Whether it is cut out of the navmesh, so paths go around it.</summary>
    [Tooltip("Whether it is cut out of the navmesh, so paths are planned around it rather than only steered around.")]
    public bool Carve;

    /// <summary>How far it moves, in meters, before it is moving: a carved one is cut again where it is.</summary>
    [Tooltip("How far it moves, in meters, before it counts as moving: carved, it is cut out again where it is then.")]
    public float MoveThreshold = 0.1f;

    /// <summary>How long it stands still, in seconds, before it is cut out of the navmesh.</summary>
    [Tooltip("How long it stands still, in seconds, before it is cut out of the navmesh.")]
    public float TimeToStationary = 0.5f;

    /// <summary>Whether it is cut out only once it stands still; off, it is cut out again wherever it moves.</summary>
    [Tooltip("Whether it is cut out only while it stands still. Off, it is cut out again each time it moves: dearer.")]
    public bool CarveOnlyStationary = true;

    /// <summary>A box a meter each way, not cut out of the navmesh.</summary>
    public NavMeshObstacle3D()
    {
    }
}
