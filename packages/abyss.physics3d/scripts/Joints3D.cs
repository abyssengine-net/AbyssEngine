using System.Numerics;
using System.Runtime.InteropServices;
using Abyss.Core;

namespace Abyss.Physics3D;

/// <summary>Which joint broke: <see cref="JointBroken3D.Joint"/>.</summary>
public enum Joint3DKind
{
    /// <summary>A <see cref="FixedJoint3D"/>.</summary>
    Fixed = 0,

    /// <summary>A <see cref="BallJoint3D"/>.</summary>
    Ball = 1,

    /// <summary>A <see cref="HingeJoint3D"/>.</summary>
    Hinge = 2,

    /// <summary>A <see cref="SliderJoint3D"/>.</summary>
    Slider = 3,

    /// <summary>A <see cref="DistanceJoint3D"/>.</summary>
    Distance = 4,

    /// <summary>A <see cref="SpringJoint3D"/>.</summary>
    Spring = 5,

    /// <summary>A <see cref="RagdollJoint3D"/>.</summary>
    Ragdoll = 6,
}

/// <summary>What a hinge's or a slider's motor does.</summary>
public enum JointMotor3D
{
    /// <summary>Nothing: the joint moves as it is pushed.</summary>
    Off = 0,

    /// <summary>Drives it at its Motor Speed, as hard as its most force or torque lets it.</summary>
    Speed = 1,

    /// <summary>
    /// Drives it to its target angle or place and holds it there, as a spring of its Motor Frequency
    /// and Motor Damping Ratio would, as hard as its most force or torque lets it: a servo.
    /// </summary>
    Target = 2,
}

/// <summary>
/// Two bodies held together as they were as it was made, as if welded: the body this is on - the
/// nearest Rigidbody 3D at or above its entity - and <see cref="ConnectedBody"/>, or the world where
/// that is none.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the two are held</b> is <see cref="Anchor"/> on this body, in its entity's own units, and
/// <see cref="ConnectedAnchor"/> on the other, in that entity's, or in the world's where there is
/// none; with <see cref="AutoConfigureConnectedAnchor"/> the joint is made with the connected anchor
/// where the anchor is, and says where that was.
/// </para>
/// <para>
/// It breaks - taken off its entity, and said in <see cref="Physics3D.JointsBroken"/> - when it holds
/// harder than <see cref="BreakForce"/> or <see cref="BreakTorque"/>.
/// </para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#fixed-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct FixedJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies held at one point and turning about it every way, as a ball in its socket or a lamp on
/// its chain: the body this is on and <see cref="ConnectedBody"/>, or a point in the world where that
/// is none. A <see cref="RagdollJoint3D"/> is one with limits.
/// </summary>
/// <remarks>Anchors and breaking as <see cref="FixedJoint3D"/>'s.</remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#ball-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct BallJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies held turning about one line, as a door on its hinges or a wheel on its axle: the body
/// this is on and <see cref="ConnectedBody"/>, or the world where that is none. Its motor turns it, to a
/// speed or to an angle; its limits stop it turning past two angles.
/// </summary>
/// <remarks>
/// <para>
/// The line is through <see cref="Anchor"/>, along <see cref="Axis"/> in its entity's own units, and
/// turns with it. Its angle is this body's turn about it from the connected one's, from the angle
/// they were at as it was made, anticlockwise looking down the axis: <see cref="LowerAngle"/> no more
/// than nothing, <see cref="UpperAngle"/> no less, each within a half turn.
/// </para>
/// <para>Anchors and breaking as <see cref="FixedJoint3D"/>'s.</para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#hinge-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct HingeJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

    /// <summary>What it turns about, in its entity's own units: up, for a door.</summary>
    [Tooltip("What it turns about, in its own units: up, for a door.")]
    public Vector3 Axis = Vector3.UnitY;

    /// <summary>What the motor does: nothing, drive it at a speed, or to an angle.</summary>
    [Tooltip("Off; Speed turns it at Motor Speed; Target turns it to Target Angle and holds it there.")]
    public JointMotor3D Motor;

    /// <summary>How fast the motor turns it, in degrees a second, anticlockwise looking down the axis.</summary>
    [Tooltip("How fast the motor turns it, in degrees a second, anticlockwise looking down the axis.")]
    public float MotorSpeed;

    /// <summary>The angle the motor turns it to, in degrees from where it was made, within its limits.</summary>
    [Tooltip("The angle the motor turns it to and holds, in degrees from where it was made.")]
    public float TargetAngle;

    /// <summary>How stiffly the motor holds it at its target, in times a second it would bounce there.</summary>
    [Tooltip("How stiffly the motor holds it at its target, in bounces a second.")]
    public float MotorFrequency = 2f;

    /// <summary>How the motor's spring is slowed at its target: 0 not at all, 1 at once.</summary>
    [Tooltip("How the motor's bounce at its target dies away: 0 never, 1 at once.")]
    [Range(0, 1)]
    public float MotorDampingRatio = 1f;

    /// <summary>The most torque the motor turns it with, in newton meters.</summary>
    [Tooltip("The most torque the motor turns it with, in newton meters.")]
    public float MaxMotorTorque = 10000f;

    /// <summary>Whether it stops turning at <see cref="LowerAngle"/> and <see cref="UpperAngle"/>.</summary>
    [Tooltip("Whether it stops turning past the lower and upper angles.")]
    public bool UseLimits;

    /// <summary>The least it turns, in degrees from where it was made: from a half turn back to nothing.</summary>
    [Tooltip("The least it turns, in degrees from where it was made.")]
    [Range(-180, 0)]
    public float LowerAngle;

    /// <summary>The most it turns, in degrees from where it was made: from nothing to a half turn.</summary>
    [Tooltip("The most it turns, in degrees from where it was made.")]
    [Range(0, 180)]
    public float UpperAngle = 90f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}

/// <summary>
/// Two bodies held sliding along one line, as a drawer or a lift, kept at the turn they were made at:
/// the body this is on and <see cref="ConnectedBody"/>, or the world where that is none. Its motor
/// drives it along, to a speed or to a place; its limits stop it past two places.
/// </summary>
/// <remarks>
/// The line is through <see cref="Anchor"/>, along <see cref="Axis"/> in its entity's own units. Its
/// translation is how far this body has slid along it from where it was made: <see cref="LowerTranslation"/>
/// no more than nothing, <see cref="UpperTranslation"/> no less. Anchors and breaking as
/// <see cref="FixedJoint3D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#slider-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct SliderJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

    /// <summary>Which way it slides, in its entity's own units.</summary>
    [Tooltip("Which way it slides, in its own units.")]
    public Vector3 Axis = Vector3.UnitX;

    /// <summary>What the motor does: nothing, drive it at a speed, or to a place.</summary>
    [Tooltip("Off; Speed drives it at Motor Speed; Target drives it to Target Position and holds it there.")]
    public JointMotor3D Motor;

    /// <summary>How fast the motor drives it along its axis, in meters a second.</summary>
    [Tooltip("How fast the motor drives it along its axis, in meters a second.")]
    public float MotorSpeed;

    /// <summary>Where the motor drives it to, in meters along its axis from where it was made, within its limits.</summary>
    [Tooltip("Where the motor drives it to and holds it, in meters from where it was made.")]
    public float TargetPosition;

    /// <summary>How stiffly the motor holds it at its target, in times a second it would bounce there.</summary>
    [Tooltip("How stiffly the motor holds it at its target, in bounces a second.")]
    public float MotorFrequency = 2f;

    /// <summary>How the motor's spring is slowed at its target: 0 not at all, 1 at once.</summary>
    [Tooltip("How the motor's bounce at its target dies away: 0 never, 1 at once.")]
    [Range(0, 1)]
    public float MotorDampingRatio = 1f;

    /// <summary>The most force the motor drives it with, in newtons.</summary>
    [Tooltip("The most force the motor drives it with, in newtons.")]
    public float MaxMotorForce = 10000f;

    /// <summary>Whether it stops at <see cref="LowerTranslation"/> and <see cref="UpperTranslation"/>.</summary>
    [Tooltip("Whether it stops sliding past the lower and upper translations.")]
    public bool UseLimits;

    /// <summary>The least it slides, in meters from where it was made: nothing or less.</summary>
    [Tooltip("The least it slides, in meters from where it was made: nothing or less.")]
    public float LowerTranslation;

    /// <summary>The most it slides, in meters from where it was made: nothing or more.</summary>
    [Tooltip("The most it slides, in meters from where it was made: nothing or more.")]
    public float UpperTranslation = 1f;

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
/// is made, and it says what that was. Anchors and breaking as <see cref="FixedJoint3D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#distance-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct DistanceJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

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
/// A frequency of 0 is a spring as stiff as there is: a rod. Distance as <see cref="DistanceJoint3D"/>'s;
/// anchors and breaking as <see cref="FixedJoint3D"/>'s.
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#spring-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct SpringJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.</summary>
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
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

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
/// A limb held to what it hangs from, as a shoulder or a knee is: the body this is on and
/// <see cref="ConnectedBody"/>, or a point in the world where that is none, held at one point, its
/// <see cref="Axis"/> swinging no further from where it was than a cone and twisting about itself
/// within a range.
/// </summary>
/// <remarks>
/// <para>
/// The cone is about <see cref="Axis"/> as it was made: the axis swings up to <see cref="SwingAngle"/>
/// toward <see cref="SwingAxis"/> and away, and up to <see cref="SwingAngleAcross"/> square to that,
/// an ellipse between; the limb twists about its axis from <see cref="LowerTwist"/> to
/// <see cref="UpperTwist"/>, from the twist it was made at. All in degrees.
/// </para>
/// <para>Anchors and breaking as <see cref="FixedJoint3D"/>'s.</para>
/// </remarks>
[AbyssComponent(Page = "manual/physics-3d/joints#ragdoll-joint-3d")]
[StructLayout(LayoutKind.Sequential)]
public partial struct RagdollJoint3D
{
    /// <summary>The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.</summary>
    [Tooltip("What the limb hangs from, dragged from the Hierarchy; none holds it to a point in the world.")]
    public EntityRef ConnectedBody;

    /// <summary>Whether the two bodies still meet each other.</summary>
    [Tooltip("Whether the two bodies still collide with each other.")]
    public bool EnableCollision;

    /// <summary>Whether the connected anchor is made where the anchor is as the joint is made.</summary>
    [Tooltip("Makes the connected anchor where the anchor is, as the joint is made.")]
    public bool AutoConfigureConnectedAnchor = true;

    /// <summary>Where it holds this body, in its entity's own units.</summary>
    [Tooltip("Where it holds this body, in its own units.")]
    public Vector3 Anchor;

    /// <summary>Where it holds the other, in its entity's own units, or in the world's where there is none.</summary>
    [Tooltip("Where it holds the other body, in its own units, or in the world's where there is none.")]
    public Vector3 ConnectedAnchor;

    /// <summary>Along the limb, in its entity's own units: what it twists about, the middle of the cone it swings in.</summary>
    [Tooltip("Along the limb, in its own units: what it twists about, and the middle of the cone it swings in.")]
    public Vector3 Axis = Vector3.UnitY;

    /// <summary>Across the limb, in its entity's own units: the way it swings as far as <see cref="SwingAngle"/>.</summary>
    [Tooltip("Across the limb, in its own units: the way it swings as far as Swing Angle.")]
    public Vector3 SwingAxis = Vector3.UnitX;

    /// <summary>How far its axis swings toward <see cref="SwingAxis"/> and away, in degrees.</summary>
    [Tooltip("How far it swings toward Swing Axis and away, in degrees.")]
    [Range(0, 180)]
    public float SwingAngle = 45f;

    /// <summary>How far its axis swings square to <see cref="SwingAxis"/>, either way, in degrees.</summary>
    [Tooltip("How far it swings square to Swing Axis, either way, in degrees.")]
    [Range(0, 180)]
    public float SwingAngleAcross = 45f;

    /// <summary>The least it twists about its axis, in degrees from the twist it was made at.</summary>
    [Tooltip("The least it twists about its axis, in degrees from the twist it was made at.")]
    [Range(-180, 180)]
    public float LowerTwist = -30f;

    /// <summary>The most it twists about its axis, in degrees from the twist it was made at.</summary>
    [Tooltip("The most it twists about its axis, in degrees from the twist it was made at.")]
    [Range(-180, 180)]
    public float UpperTwist = 30f;

    /// <summary>The force it breaks at, in newtons; infinity never.</summary>
    [Tooltip("The force it breaks at, in newtons; Infinity never breaks.")]
    public float BreakForce = float.PositiveInfinity;

    /// <summary>The torque it breaks at, in newton meters; infinity never.</summary>
    [Tooltip("The torque it breaks at, in newton meters; Infinity never breaks.")]
    public float BreakTorque = float.PositiveInfinity;
}
