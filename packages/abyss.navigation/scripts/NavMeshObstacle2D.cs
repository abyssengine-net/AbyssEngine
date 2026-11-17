using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Navigation;

/// <summary>The shape of a <see cref="NavMeshObstacle2D"/>.</summary>
public enum NavMeshObstacleShape2D
{
    /// <summary>A box, turned as its entity is.</summary>
    Box,

    /// <summary>A circle.</summary>
    Circle,
}

/// <summary>
/// Something <see cref="NavMeshAgent2D"/>s go around while the game plays, in 2D: a cart pushed into a
/// doorway, a gate that closes. While it moves, the agents near it steer around it as they steer around
/// each other; with <see cref="Carve"/> it is cut out of the navmesh once it has stood still for
/// <see cref="TimeToStationary"/>, so paths are planned around it.
/// </summary>
/// <remarks>Its shape is where its entity's GlobalTransform puts it, scaled and turned as the entity is.</remarks>
[AbyssComponent(Page = "manual/navigation/obstacles#nav-mesh-obstacle-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct NavMeshObstacle2D
{
    /// <summary>Its shape.</summary>
    [Tooltip("A box, turned as its entity is, or a circle.")]
    public NavMeshObstacleShape2D Shape = NavMeshObstacleShape2D.Box;

    /// <summary>Its middle, from its entity's, in the entity's units.</summary>
    [Tooltip("Its middle, from its entity's, in the entity's units.")]
    public Vector2 Center;

    /// <summary>A box's size each way, in the entity's units.</summary>
    [Tooltip("The box's size each way, in the entity's units.")]
    public Vector2 Size = Vector2.One;

    /// <summary>A circle's radius, in the entity's units.</summary>
    [Tooltip("The circle's radius, in the entity's units.")]
    public float Radius = 0.5f;

    /// <summary>Whether it is cut out of the navmesh, so paths go around it.</summary>
    [Tooltip("Whether it is cut out of the navmesh, so paths are planned around it rather than only steered around.")]
    public bool Carve;

    /// <summary>How far it moves before it is moving: a carved one is cut again where it is.</summary>
    [Tooltip("How far it moves, in units, before it counts as moving: carved, it is cut out again where it is then.")]
    public float MoveThreshold = 0.1f;

    /// <summary>How long it stands still, in seconds, before it is cut out of the navmesh.</summary>
    [Tooltip("How long it stands still, in seconds, before it is cut out of the navmesh.")]
    public float TimeToStationary = 0.5f;

    /// <summary>Whether it is cut out only once it stands still; off, it is cut out again wherever it moves.</summary>
    [Tooltip("Whether it is cut out only while it stands still. Off, it is cut out again each time it moves: dearer.")]
    public bool CarveOnlyStationary = true;

    /// <summary>A box a unit each way, not cut out of the navmesh.</summary>
    public NavMeshObstacle2D()
    {
    }
}
