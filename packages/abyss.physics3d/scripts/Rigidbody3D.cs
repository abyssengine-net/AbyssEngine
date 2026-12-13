using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>How a body moves: <see cref="Rigidbody3D.Type"/>.</summary>
public enum BodyType3D
{
    /// <summary>Moved by gravity, by what it meets and by forces.</summary>
    Dynamic = 0,

    /// <summary>Moved by its velocity alone, as code sets it; pushes what is dynamic and is not pushed.</summary>
    Kinematic = 1,

    /// <summary>Not moved by physics at all: ground and walls.</summary>
    Static = 2,
}

/// <summary>Whether a body is drawn between fixed steps: <see cref="Rigidbody3D.Interpolate"/>.</summary>
public enum Interpolation3D
{
    /// <summary>Drawn where the last step put it.</summary>
    None = 0,

    /// <summary>Drawn between where the last two steps put it, smooth at any frame rate, a step behind.</summary>
    Interpolate = 1,
}

/// <summary>How a body is kept from passing through what it meets: <see cref="Rigidbody3D.CollisionDetection"/>.</summary>
public enum CollisionDetection3D
{
    /// <summary>Where it is at each step: cheap, and a fast small body can pass through a thin one.</summary>
    Discrete = 0,

    /// <summary>Along its way between steps too: a bullet's.</summary>
    Continuous = 1,
}

/// <summary>
/// Which ways a body never moves or turns, along and about the world's axes: <see cref="Rigidbody3D.Freeze"/>.
/// A body frozen every way is moved as a kinematic one is, by code alone.
/// </summary>
[Flags]
public enum Freeze3D
{
    /// <summary>It moves and turns every way.</summary>
    None = 0,

    /// <summary>It never moves along X.</summary>
    PositionX = 1,

    /// <summary>It never moves along Y.</summary>
    PositionY = 2,

    /// <summary>It never moves along Z.</summary>
    PositionZ = 4,

    /// <summary>It never turns about X.</summary>
    RotationX = 8,

    /// <summary>It never turns about Y.</summary>
    RotationY = 16,

    /// <summary>It never turns about Z.</summary>
    RotationZ = 32,
}

/// <summary>
/// A body Physics 3D moves: by gravity, by what it meets and by what code does to it, its colliders -
/// a <see cref="BoxCollider3D"/> and the others on the same entity, and those on the entities under
/// it that have no Rigidbody 3D nearer - what it meets with. Its place is the entity's Transform; its
/// velocities are what the last step left, and setting them is what code moves it by.
/// </summary>
/// <remarks>
/// Forces, impulses and a move to a place are asked of <see cref="Physics3D"/>, which applies them at
/// the next step. An entity with colliders and no body at or above it is ground: it does not move. A
/// child with a Rigidbody 3D of its own is a body of its own.
/// In a networked game, a server sends it to the player predicting a character, whose game moves the
/// character again from the server's velocity as it puts the character right.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/bodies#rigidbody-3d")]
[Replicated(PredictionOnly = true)]
[StructLayout(LayoutKind.Sequential)]
public partial struct Rigidbody3D
{
    /// <summary>How it moves.</summary>
    [Tooltip("Dynamic is moved by gravity and what it meets; Kinematic by its velocity alone; Static not at all.")]
    public BodyType3D Type = BodyType3D.Dynamic;

    /// <summary>
    /// Whether its mass is worked out from its colliders, each its volume times its Density, rather
    /// than <see cref="Mass"/>, which the step then says it was.
    /// </summary>
    [Tooltip("Works its mass out from its colliders, each its volume times its Density, and shows it in Mass.")]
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

    /// <summary>Which ways it never moves or turns, along and about the world's axes: a character that stays upright never turns about X or Z.</summary>
    [Tooltip("Which ways it never moves or turns, along and about the world's axes.")]
    public Freeze3D Freeze;

    /// <summary>Whether it is drawn between fixed steps.</summary>
    [Tooltip("Interpolate draws it between the last two steps: smooth at any frame rate, a step behind.")]
    public Interpolation3D Interpolate = Interpolation3D.None;

    /// <summary>How it is kept from passing through what it meets.</summary>
    [Tooltip("Continuous keeps a fast body from passing through a thin one, at a cost.")]
    public CollisionDetection3D CollisionDetection = CollisionDetection3D.Discrete;

    /// <summary>How fast it moves, in meters a second: what the last step left, and what code sets to move it.</summary>
    [Tooltip("How fast it moves, in meters a second.")]
    public Vector3 LinearVelocity;

    /// <summary>How fast it turns about each of the world's axes, in degrees a second, anticlockwise looking down the axis.</summary>
    [Tooltip("How fast it turns about each of the world's axes, in degrees a second.")]
    public Vector3 AngularVelocity;
}
