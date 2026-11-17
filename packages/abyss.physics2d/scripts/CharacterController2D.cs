using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>
/// A character, moved as it is told rather than pushed about as a body is: the Rigidbody 2D on its
/// entity, moved as a Kinematic one whatever its Type, and its Capsule Collider 2D the shape it moves
/// as. Its Rigidbody 2D's LinearVelocity is where it goes — what code sets to walk it and to jump,
/// what the last step left, less what went into a wall or a ceiling and, on the ground, its speed
/// down — and its Gravity Scale how hard it falls, 0 for a game seen from above.
/// </summary>
/// <remarks>
/// <para>
/// Each fixed step it slides along what it meets instead of going into it: up a slope no steeper
/// than <see cref="SlopeLimit"/>, which it stands on without sliding down; down one steeper; up onto
/// a ledge no higher than <see cref="StepOffset"/>; and down a slope or off a step kept to the ground
/// within <see cref="SnapToGround"/>. Standing on a body that moves — a platform, an elevator — it is
/// carried with it, and keeps the body's velocity as it jumps or walks off. A dynamic body in its way
/// is pushed as the two masses say, its Rigidbody 2D's Mass its own, and what it stands on bears its
/// weight. Other bodies meet it as a Kinematic body: what falls on it rests on it, and triggers and
/// queries find it.
/// </para>
/// <para>
/// What the last step left — <see cref="IsGrounded"/>, <see cref="Ground"/>, <see cref="OnWall"/>,
/// <see cref="OnCeiling"/> — is what a system reads to decide what the character does next: a jump
/// only from the ground, say.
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

    /// <summary>The body it stood on — the entity with its Rigidbody 2D, or ground — or 0.</summary>
    [HideInInspector]
    public ulong Ground;

    /// <summary>Whether something steeper than <see cref="SlopeLimit"/> was beside it after the last step.</summary>
    [HideInInspector]
    public bool OnWall;

    /// <summary>Whether something was over it after the last step, facing down within <see cref="SlopeLimit"/>.</summary>
    [HideInInspector]
    public bool OnCeiling;
}
