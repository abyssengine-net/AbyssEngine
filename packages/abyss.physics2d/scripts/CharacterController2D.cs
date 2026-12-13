using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// A character that moves as told instead of being pushed like a body: the Rigidbody 2D on its entity,
/// moved as Kinematic whatever its Type, with its Capsule Collider 2D as its shape. Its Rigidbody 2D's
/// LinearVelocity is where it goes (what code sets to walk and jump, what the last step left, minus
/// what went into walls or ceilings and, on the ground, its downward speed), and its Gravity Scale how
/// hard it falls, 0 for a top-down game.
/// </summary>
/// <remarks>
/// <para>
/// Each fixed step it slides along what it meets instead of into it: up slopes no steeper than
/// <see cref="SlopeLimit"/>, which it stands on without sliding; down steeper ones; up ledges no higher
/// than <see cref="StepOffset"/>; and down slopes and off steps while kept on the ground within
/// <see cref="SnapToGround"/>. On a moving body (a platform, an elevator) it is carried, and keeps the
/// body's velocity when it jumps or walks off. A dynamic body in its way is pushed according to the two
/// masses, its own being its Rigidbody 2D's Mass, and what it stands on bears its weight. Other bodies
/// treat it as a Kinematic body: what falls on it rests on it, and triggers and queries find it.
/// </para>
/// <para>
/// The last step's results (<see cref="IsGrounded"/>, <see cref="Ground"/>, <see cref="OnWall"/>,
/// <see cref="OnCeiling"/>) are what a system reads to decide the character's next move, such as
/// jumping only from the ground.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/characters#character-controller-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct CharacterController2D
{
    /// <summary>The steepest slope it stands on and walks up, in degrees from level; steeper is a wall.</summary>
    [Tooltip("The steepest slope it stands on and walks up, in degrees; one steeper is a wall it slides down.")]
    [Range(0, 90)]
    public float SlopeLimit = 45f;

    /// <summary>The highest ledge it steps up onto as it walks, in meters.</summary>
    [Tooltip("The highest ledge it steps up onto as it walks, in meters.")]
    public float StepOffset = 0.2f;

    /// <summary>How far below it ground is looked for as it walks down a slope or off a step, in meters, to stay on it.</summary>
    [Tooltip("How far below it ground is looked for as it walks down a slope or off a step, in meters, so it stays on it.")]
    public float SnapToGround = 0.1f;

    /// <summary>Whether it stood on ground after the last step: something no steeper than <see cref="SlopeLimit"/> under it.</summary>
    [HideInInspector]
    public bool IsGrounded;

    /// <summary>The normal of the ground it stood on, a unit long; zero off the ground.</summary>
    [HideInInspector]
    public Vector2 GroundNormal;

    /// <summary>The body it stood on - the entity with its Rigidbody 2D, or ground - or none.</summary>
    [HideInInspector]
    public EntityRef Ground;

    /// <summary>Whether something steeper than <see cref="SlopeLimit"/> was beside it after the last step.</summary>
    [HideInInspector]
    public bool OnWall;

    /// <summary>Whether something was over it after the last step, facing down within <see cref="SlopeLimit"/>.</summary>
    [HideInInspector]
    public bool OnCeiling;
}
