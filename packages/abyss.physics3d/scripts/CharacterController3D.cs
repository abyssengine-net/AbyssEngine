using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// A character that moves as told instead of being pushed like a body: the Rigidbody 3D on its entity,
/// moved as Kinematic whatever its Type, with its Capsule Collider 3D as its upright shape, its
/// Cylinder Collider 3D, upright and flat underneath, or its Box Collider 3D, axis-aligned and flat
/// underneath (a cylinder or a box stands on an edge while any part is over it, where a capsule's
/// round foot rolls off edges and up them, which a first-person or a block game does not want; a box
/// meets walls flat). Its Rigidbody 3D's LinearVelocity is where it goes (what code sets to walk and jump, what
/// the last step left, minus what went into walls or ceilings and, on the ground, its downward
/// speed), and its Gravity Scale how hard it falls.
/// </summary>
/// <remarks>
/// <para>
/// Each fixed step Jolt's character moves it along what it meets instead of into it: up slopes no
/// steeper than <see cref="SlopeLimit"/>, which it stands on without sliding; not up steeper ones; up
/// steps no higher than <see cref="StepOffset"/>; and down slopes and off steps while kept on the
/// ground within <see cref="SnapToGround"/>. It steps and is kept to the ground only walking: in the
/// air a ledge's face is a wall, so a jump lands on a ledge only by clearing it. On a moving body (a platform, an elevator) it is carried,
/// and keeps the body's velocity when it jumps or walks off. A dynamic body in its way is pushed
/// according to its Rigidbody 3D's Mass, by at most <see cref="MaxStrength"/>, and what it stands on
/// bears its weight. The world treats it as a Kinematic body: what falls on it rests on it, and
/// triggers, queries and other characters find it.
/// </para>
/// <para>
/// The last step's results (<see cref="IsGrounded"/>, <see cref="Ground"/>, <see cref="OnWall"/>,
/// <see cref="OnCeiling"/>) are what a system reads to decide the character's next move, such as
/// jumping only from the ground. Up is opposite to the gravity in Physics 3D's settings.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/characters#character-controller-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CharacterController3D
{
    /// <summary>The steepest slope it stands on and walks up, in degrees from level; steeper is a wall.</summary>
    [Tooltip("The steepest slope it stands on and walks up, in degrees; one steeper is a wall it does not climb.")]
    [Range(0, 90)]
    public float SlopeLimit = 45f;

    /// <summary>The highest step it walks up onto from the ground, in meters; in the air it climbs nothing.</summary>
    [Tooltip("The highest step it walks up onto from the ground, in meters. In the air it climbs nothing.")]
    public float StepOffset = 0.3f;

    /// <summary>How far below it ground is looked for as it walks down a slope or off a step, in meters, to stay on it.</summary>
    [Tooltip("How far below it ground is looked for as it walks down a slope or off a step, in meters, so it stays on it.")]
    public float SnapToGround = 0.3f;

    /// <summary>The most it pushes a dynamic body in its way with, in newtons.</summary>
    [Tooltip("The most it pushes a dynamic body in its way with, in newtons: a person shoves a crate, not a truck.")]
    public float MaxStrength = 100f;

    /// <summary>Whether it stood on ground after the last step: something no steeper than <see cref="SlopeLimit"/> under it.</summary>
    [HideInInspector]
    public bool IsGrounded;

    /// <summary>The normal of the ground it stood on, a unit long; zero off the ground.</summary>
    [HideInInspector]
    public Vector3 GroundNormal;

    /// <summary>The body it stood on - the entity with its Rigidbody 3D, or ground - or none.</summary>
    [HideInInspector]
    public EntityRef Ground;

    /// <summary>Whether something steeper than <see cref="SlopeLimit"/> was beside it after the last step.</summary>
    [HideInInspector]
    public bool OnWall;

    /// <summary>Whether something was over it after the last step, facing down as steeply as a wall stands.</summary>
    [HideInInspector]
    public bool OnCeiling;
}
