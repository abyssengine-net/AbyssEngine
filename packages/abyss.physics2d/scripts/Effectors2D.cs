using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// A one-way platform: the colliders on its entity met only from along its up — what lands on it
/// from above rests on it, and what comes up from below or in from the side passes through — by
/// bodies and characters alike.
/// </summary>
/// <remarks>
/// <para>
/// <b>Its up</b> is its entity's, as its GlobalTransform turns it, turned <see cref="RotationalOffset"/>
/// degrees more; <see cref="SurfaceArc"/> is how wide the way it is met from is, about its up: 180, the
/// whole top side, a side square to the up passing as the bottom does.
/// </para>
/// <para>
/// <b>What is deep inside it</b> passes on whichever way it goes, so a body jumping up through it is
/// not caught halfway and lands on it once it is above. To drop down through one, a game has a body
/// and the platform not meet for a while: <see cref="Physics2D.IgnoreCollision"/>.
/// </para>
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
