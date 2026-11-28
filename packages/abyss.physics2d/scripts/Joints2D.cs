using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics2D;

/// <summary>Which joint broke: <see cref="JointBroken2D.Joint"/>.</summary>
public enum Joint2DKind
{
    /// <summary>A <see cref="HingeJoint2D"/>.</summary>
    Hinge = 0,

    /// <summary>A <see cref="SliderJoint2D"/>.</summary>
    Slider = 1,

    /// <summary>A <see cref="WheelJoint2D"/>.</summary>
    Wheel = 2,

    /// <summary>A <see cref="DistanceJoint2D"/>.</summary>
    Distance = 3,

    /// <summary>A <see cref="SpringJoint2D"/>.</summary>
    Spring = 4,

    /// <summary>A <see cref="FixedJoint2D"/>.</summary>
    Fixed = 5,
}

/// <summary>
/// Two bodies held turning about one point, as a door on its hinge or a wheel on its axle: the body
/// this is on - the nearest Rigidbody 2D at or above its entity - and <see cref="ConnectedBody"/>, or
/// a point in the world where that is none. Its motor turns it; its limits stop it turning past two
/// angles.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the two are held</b> is <see cref="Anchor"/> on this body, in its entity's own units, and
/// <see cref="ConnectedAnchor"/> on the other, in that entity's, or in the world's where there is
/// none; with <see cref="AutoConfigureConnectedAnchor"/> the joint is made with the connected anchor
/// where the anchor is, and says where that was.
/// </para>
/// <para>
/// Its angle is this body's turn from the connected one's, from the angle they were at as it was made;
/// <see cref="LowerAngle"/> and <see cref="UpperAngle"/> are from there, in degrees, each within 178
/// either way, as Box2D measures a hinge's angle no further than a half turn. It breaks - taken
/// off its entity, and said in <see cref="Physics2D.JointsBroken"/> - when it holds harder than
/// <see cref="BreakForce"/> or <see cref="BreakTorque"/>.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#hinge-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct HingeJoint2D
{
    /// <summary>The other body: an entity with a Rigidbody 2D, or under one; none for a point in the world.</summary>
    [Tooltip("The other body it holds, dragged from the Hierarchy; none holds this one to a point in the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor = true;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>Whether the motor turns it.</summary>
    [Tooltip("Whether the motor turns it.")]
    public bool UseMotor;

    /// <summary>How fast the motor turns this body against the other, in degrees a second, anticlockwise.</summary>
    [Tooltip("How fast the motor turns it, in degrees a second, anticlockwise.")]
    public float MotorSpeed;

    /// <summary>The most torque the motor turns it with, in newton meters.</summary>
    [Tooltip("The most torque the motor turns it with, in newton meters.")]
    public float MaxMotorTorque = 10000f;

    /// <summary>Whether it stops turning at <see cref="LowerAngle"/> and <see cref="UpperAngle"/>.</summary>
    [Tooltip("Whether it stops turning past the lower and upper angles.")]
    public bool UseLimits;

    /// <summary>The least it turns, in degrees from where it was made: no further than a half turn either way, as Box2D measures a hinge's angle.</summary>
    [Tooltip("The least it turns, in degrees from where it was made.")]
    [Range(-178, 178)]
    public float LowerAngle;

    /// <summary>The most it turns, in degrees from where it was made: no further than a half turn either way.</summary>
    [Tooltip("The most it turns, in degrees from where it was made.")]
    [Range(-178, 178)]
    public float UpperAngle = 90f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies held sliding along a line, as a drawer or a lift: the body this is on and
/// <see cref="ConnectedBody"/>, or the world where that is none, kept at the angle they were made at.
/// Its motor drives it along; its limits stop it past two places.
/// </summary>
/// <remarks>
/// The line is at <see cref="Angle"/> degrees in the world as the joint is made, through
/// <see cref="Anchor"/>, and turns with the connected body after. Its translation is how far this
/// body has slid along it from where it was made, which <see cref="LowerTranslation"/> and
/// <see cref="UpperTranslation"/> bound. Anchors and breaking as <see cref="HingeJoint2D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#slider-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct SliderJoint2D
{
    /// <summary>The other body: an entity with a Rigidbody 2D, or under one; none for the world.</summary>
    [Tooltip("The other body it holds, dragged from the Hierarchy; none holds this one to the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor = true;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>Which way it slides, in degrees anticlockwise from the world's X as it is made.</summary>
    [Tooltip("Which way it slides, in degrees anticlockwise from the world's X as it is made.")]
    public float Angle;

    /// <summary>Whether the motor drives it.</summary>
    [Tooltip("Whether the motor drives it along.")]
    public bool UseMotor;

    /// <summary>How fast the motor drives it, in meters a second.</summary>
    [Tooltip("How fast the motor drives it, in meters a second.")]
    public float MotorSpeed;

    /// <summary>The most force the motor drives it with, in newtons.</summary>
    [Tooltip("The most force the motor drives it with, in newtons.")]
    public float MaxMotorForce = 10000f;

    /// <summary>Whether it stops at <see cref="LowerTranslation"/> and <see cref="UpperTranslation"/>.</summary>
    [Tooltip("Whether it stops sliding past the lower and upper translations.")]
    public bool UseLimits;

    /// <summary>The least it slides, in meters from where it was made.</summary>
    [Tooltip("The least it slides, in meters from where it was made.")]
    public float LowerTranslation;

    /// <summary>The most it slides, in meters from where it was made.</summary>
    [Tooltip("The most it slides, in meters from where it was made.")]
    public float UpperTranslation = 1f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// A wheel on a body: <see cref="ConnectedBody"/>, the wheel, turning freely about
/// <see cref="ConnectedAnchor"/> and held to the body this is on - the car - by a suspension along a
/// line, a spring of <see cref="SuspensionFrequency"/> and <see cref="SuspensionDampingRatio"/>. Its
/// motor turns the wheel.
/// </summary>
/// <remarks>
/// The suspension is at <see cref="SuspensionAngle"/> degrees in the world as the joint is made, 90
/// straight up, and turns with the car after. Anchors and breaking as <see cref="HingeJoint2D"/>'s;
/// with no wheel, it holds the car to the world.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#wheel-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct WheelJoint2D
{
    /// <summary>The wheel: an entity with a Rigidbody 2D, or under one; none for the world.</summary>
    [Tooltip("The wheel, dragged from the Hierarchy; none holds this one to the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the car and its wheel still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor = true;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds the car, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the wheel, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the wheel, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>How the suspension's spring is slowed: 0 not at all, 1 at once.</summary>
    [Tooltip("How the suspension's bounce dies away: 0 never, 1 at once.")]
    [Range(0, 1)]
    public float SuspensionDampingRatio = 0.7f;

    /// <summary>How stiff the suspension's spring is, in times a second it bounces.</summary>
    [Tooltip("How stiff the suspension is, in bounces a second.")]
    public float SuspensionFrequency = 2f;

    /// <summary>Which way the suspension moves, in degrees anticlockwise from the world's X as it is made.</summary>
    [Tooltip("Which way the suspension moves, in degrees from the world's X as it is made: 90 is straight up.")]
    public float SuspensionAngle = 90f;

    /// <summary>Whether the motor turns the wheel.</summary>
    [Tooltip("Whether the motor turns the wheel.")]
    public bool UseMotor;

    /// <summary>How fast the motor turns the wheel against the car, in degrees a second, anticlockwise.</summary>
    [Tooltip("How fast the motor turns the wheel, in degrees a second, anticlockwise.")]
    public float MotorSpeed;

    /// <summary>The most torque the motor turns it with, in newton meters.</summary>
    [Tooltip("The most torque the motor turns the wheel with, in newton meters.")]
    public float MaxMotorTorque = 10000f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies kept <see cref="Distance"/> apart, as a rod between them, or with
/// <see cref="MaxDistanceOnly"/> no further, as a rope: the body this is on and
/// <see cref="ConnectedBody"/>, or a point in the world where that is none.
/// </summary>
/// <remarks>
/// With <see cref="AutoConfigureDistance"/> the distance is how far apart the anchors are as the joint
/// is made, and it says what that was. Anchors and breaking as <see cref="HingeJoint2D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#distance-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct DistanceJoint2D
{
    /// <summary>The other body: an entity with a Rigidbody 2D, or under one; none for a point in the world.</summary>
    [Tooltip("The other body it holds, dragged from the Hierarchy; none holds this one to a point in the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>Whether the distance is how far apart the anchors are as the joint is made.</summary>
    [Tooltip("Makes the distance how far apart the anchors are, as the joint is made.")]
    public bool AutoConfigureDistance = true;

    /// <summary>How far apart the anchors are kept, in meters.</summary>
    [Tooltip("How far apart the anchors are kept, in meters.")]
    public float Distance = 1f;

    /// <summary>Whether the bodies may come nearer than <see cref="Distance"/>, as on a rope, and only go no further.</summary>
    [Tooltip("Lets the bodies come nearer, as on a rope, and keeps them no further than the distance.")]
    public bool MaxDistanceOnly;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies pulled toward <see cref="Distance"/> apart by a spring of <see cref="Frequency"/> and
/// <see cref="DampingRatio"/>: the body this is on and <see cref="ConnectedBody"/>, or a point in the
/// world where that is none.
/// </summary>
/// <remarks>
/// A frequency of 0 is a spring as stiff as there is: a rod. Distance as <see cref="DistanceJoint2D"/>'s;
/// anchors and breaking as <see cref="HingeJoint2D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#spring-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct SpringJoint2D
{
    /// <summary>The other body: an entity with a Rigidbody 2D, or under one; none for a point in the world.</summary>
    [Tooltip("The other body it holds, dragged from the Hierarchy; none holds this one to a point in the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>Whether the distance is how far apart the anchors are as the joint is made.</summary>
    [Tooltip("Makes the distance how far apart the anchors are, as the joint is made.")]
    public bool AutoConfigureDistance = true;

    /// <summary>How far apart the spring pulls the anchors, in meters.</summary>
    [Tooltip("How far apart the spring pulls the anchors, in meters.")]
    public float Distance = 1f;

    /// <summary>How the spring is slowed: 0 not at all, 1 at once.</summary>
    [Tooltip("How the spring's bounce dies away: 0 never, 1 at once.")]
    [Range(0, 1)]
    public float DampingRatio;

    /// <summary>How stiff the spring is, in times a second it bounces; 0 as stiff as there is.</summary>
    [Tooltip("How stiff the spring is, in bounces a second; 0 is as stiff as a rod.")]
    public float Frequency = 1f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies held together as they were as it was made, as if welded: the body this is on and
/// <see cref="ConnectedBody"/>, or the world where that is none; stiff, or with a
/// <see cref="Frequency"/> giving like a spring.
/// </summary>
/// <remarks>Anchors and breaking as <see cref="HingeJoint2D"/>'s.</remarks>
[AbyssComponent(Page = "manual/physics-2d/joints#fixed-joint-2d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct FixedJoint2D
{
    /// <summary>The other body: an entity with a Rigidbody 2D, or under one; none for the world.</summary>
    [Tooltip("The other body it holds, dragged from the Hierarchy; none holds this one to the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor = true;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector2 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector2 ConnectedAnchor;

    /// <summary>How its give is slowed: 0 not at all, 1 at once.</summary>
    [Tooltip("How its give dies away: 0 never, 1 at once.")]
    [Range(0, 1)]
    public float DampingRatio;

    /// <summary>How stiffly it holds, in times a second it gives; 0 as stiff as there is.</summary>
    [Tooltip("How stiffly it holds, in bounces a second; 0 holds as stiff as there is.")]
    public float Frequency;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}
