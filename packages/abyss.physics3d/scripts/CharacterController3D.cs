using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>
/// A character, moved as it is told rather than pushed about as a body is: the Rigidbody 3D on its
/// entity, moved as a Kinematic one whatever its Type, and its Capsule Collider 3D the shape it moves
/// as, standing up — or its Box Collider 3D, square to the world, flat underneath: a box stands on an
/// edge as long as any of it is over it and meets a wall flat, where a capsule rolls off an edge and,
/// within its step, up one, which a block game does not want. Its Rigidbody 3D's LinearVelocity is
/// where it goes — what code sets to walk it and to jump, what the last step left, less what went
/// into a wall or a ceiling and, on the ground, its speed down — and its Gravity Scale how hard it
/// falls.
/// </summary>
/// <remarks>
/// <para>
/// Each fixed step Jolt's character moves it along what it meets instead of into it: up a slope no
/// steeper than <see cref="SlopeLimit"/>, which it stands on without sliding down; not up one steeper;
/// up a step no higher than <see cref="StepOffset"/>; and down a slope or off a step kept to the ground
/// within <see cref="SnapToGround"/>. Standing on a body that moves — a platform, an elevator — it is
/// carried with it, and keeps the body's velocity as it jumps or walks off. A dynamic body in its way is
/// pushed as its Rigidbody 3D's Mass says, by no more than <see cref="MaxStrength"/>, and what it
/// stands on bears its weight. The world meets it as a Kinematic body: what falls on it rests on it, and
/// triggers, queries and other characters find it.
/// </para>
/// <para>
/// What the last step left — <see cref="IsGrounded"/>, <see cref="Ground"/>, <see cref="OnWall"/>,
/// <see cref="OnCeiling"/> — is what a system reads to decide what the character does next: a jump
/// only from the ground, say. Up is against the gravity Physics 3D's settings say.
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

    /// <summary>The highest step it walks up onto, in meters.</summary>
    [Tooltip("The highest step it walks up onto, in meters.")]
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

    /// <summary>The body it stood on — the entity with its Rigidbody 3D, or ground — or 0.</summary>
    [HideInInspector]
    public ulong Ground;

    /// <summary>Whether something steeper than <see cref="SlopeLimit"/> was beside it after the last step.</summary>
    [HideInInspector]
    public bool OnWall;

    /// <summary>Whether something was over it after the last step, facing down as steeply as a wall stands.</summary>
    [HideInInspector]
    public bool OnCeiling;
}
