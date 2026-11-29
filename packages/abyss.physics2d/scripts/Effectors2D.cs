using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// A one-way platform: the colliders on its entity are met only from along its up direction, so what
/// lands from above rests on it, and what comes from below or the side passes through, for bodies and
/// characters alike.
/// </summary>
/// <remarks>
/// Its up is its entity's, as its GlobalTransform rotates it, plus <see cref="RotationalOffset"/>
/// degrees; <see cref="SurfaceArc"/> is how wide the solid side is around that direction (180 is the
/// whole top, with a side perpendicular to up passing through like the bottom). Anything deep inside
/// it passes on whichever way it moves, so a body jumping up through it is not caught halfway and
/// lands on it once above. To drop down through one, have the body and the platform ignore each other
/// for a while: <see cref="Physics2D.IgnoreCollision"/>.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/bodies#platform-effector-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct PlatformEffector2D
{
    /// <summary>Whether it is met from along its up alone.</summary>
    [Tooltip("Met from along its up alone: a platform jumped up through and landed on.")]
    public bool UseOneWay = true;

    /// <summary>How wide the way it is met from is, in degrees about its up.</summary>
    [Tooltip("How wide the way it is met from is, in degrees about its up: 180 is the whole top side.")]
    [Range(0, 360)]
    public float SurfaceArc = 180f;

    /// <summary>How far its up is turned from its entity's, in degrees anticlockwise.</summary>
    [Tooltip("How far its up is turned from its entity's, in degrees anticlockwise: 180 is met from below.")]
    public float RotationalOffset;
}
