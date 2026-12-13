using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>How a body moves: <see cref="Rigidbody2D.Type"/>.</summary>
public enum BodyType2D
{
    /// <summary>Moved by gravity, by what it meets and by forces.</summary>
    Dynamic = 0,

    /// <summary>Moved by its velocity alone, as code sets it; pushes what is dynamic and is not pushed.</summary>
    Kinematic = 1,

    /// <summary>Not moved by physics at all: ground and walls.</summary>
    Static = 2,
}

/// <summary>Whether a body is drawn between fixed steps: <see cref="Rigidbody2D.Interpolate"/>.</summary>
public enum Interpolation2D
{
    /// <summary>Drawn where the last step put it.</summary>
    None = 0,

    /// <summary>Drawn between where the last two steps put it, smooth at any frame rate, a step behind.</summary>
    Interpolate = 1,
}

/// <summary>How a body is kept from passing through what it meets: <see cref="Rigidbody2D.CollisionDetection"/>.</summary>
public enum CollisionDetection2D
{
    /// <summary>Where it is at each step: cheap, and a fast small body can pass through a thin one.</summary>
    Discrete = 0,

    /// <summary>Along its way between steps too: a bullet's.</summary>
    Continuous = 1,
}

/// <summary>
/// A body Physics 2D moves: by gravity, by what it meets and by what code does to it, its colliders -
/// a <see cref="BoxCollider2D"/> and the others on the same entity, and those on the entities under
/// it that have no Rigidbody 2D nearer - what it meets with. Its place is the entity's Transform,
/// across X and Y, turned about Z; its velocities are what the last step left, and setting them is
/// what code moves it by.
/// </summary>
/// <remarks>
/// Forces, impulses and a move to a place are asked of <see cref="Physics2D"/>, which applies them at
/// the next step. An entity with colliders and no body at or above it is ground: it does not move. A
/// child with a Rigidbody 2D of its own is a body of its own.
/// In a networked game, a server sends it to the player predicting a character, whose game moves the
/// character again from the server's velocity as it puts the character right.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/bodies#rigidbody-2d")]
[Replicated(PredictionOnly = true)]
[StructLayout(LayoutKind.Sequential)]
public partial struct Rigidbody2D
{
    /// <summary>How it moves.</summary>
    [Tooltip("Dynamic is moved by gravity and what it meets; Kinematic by its velocity alone; Static not at all.")]
    public BodyType2D Type = BodyType2D.Dynamic;

    /// <summary>
    /// Whether its mass is worked out from its colliders, each its size times its Density, rather
    /// than <see cref="Mass"/>, which the step then says it was.
    /// </summary>
    [Tooltip("Works its mass out from its colliders, each its area times its Density, and shows it in Mass.")]
    public bool UseAutoMass;

    /// <summary>Its mass, in kilograms, whatever its colliders' sizes; what they make it where it uses auto mass.</summary>
    [Tooltip("Its mass, in kilograms.")]
    public float Mass = 1f;

    /// <summary>How much of gravity pulls it: 1 all, 0 none, -1 upwards.</summary>
    [Tooltip("How much of gravity pulls it: 1 all of it, 0 none.")]
    public float GravityScale = 1f;

    /// <summary>How quickly its moving slows of itself, as in air.</summary>
    [Tooltip("How quickly its moving slows of itself.")]
    public float LinearDamping = 0f;

    /// <summary>How quickly its turning slows of itself.</summary>
    [Tooltip("How quickly its turning slows of itself.")]
    public float AngularDamping = 0.05f;

    /// <summary>Whether it never turns, as a character standing up does not.</summary>
    [Tooltip("Whether it never turns: a character that stays upright.")]
    public bool FreezeRotation;

    /// <summary>Whether it is drawn between fixed steps.</summary>
    [Tooltip("Interpolate draws it between the last two steps: smooth at any frame rate, a step behind.")]
    public Interpolation2D Interpolate = Interpolation2D.None;

    /// <summary>How it is kept from passing through what it meets.</summary>
    [Tooltip("Continuous keeps a fast body from passing through a thin one, at a cost.")]
    public CollisionDetection2D CollisionDetection = CollisionDetection2D.Discrete;

    /// <summary>How fast it moves, in meters a second: what the last step left, and what code sets to move it.</summary>
    [Tooltip("How fast it moves, in meters a second.")]
    public Vector2 LinearVelocity;

    /// <summary>How fast it turns, in degrees a second, anticlockwise.</summary>
    [Tooltip("How fast it turns, in degrees a second, anticlockwise.")]
    public float AngularVelocity;
}
