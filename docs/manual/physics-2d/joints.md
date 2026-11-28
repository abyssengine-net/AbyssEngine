# Joints

A joint connects two bodies, or one body to a point in the world, such as a door on a hinge or a wheel on a car.

## Add a joint

1. Add the joint to one of the two bodies. The editor adds a Rigidbody 2D if there's none.
2. Drag the other body from the **Hierarchy** into **Connected Body**. Leave it empty to hold the body to a point in the world.
3. Click **Edit Joint** at the top of the joint's section, and drag the anchor dots in the Scene view. The **Connected Anchor** dot shows when **Auto Configure Connected Anchor** is off.

The joint is created when Play starts. A joint that can hold nothing, such as one whose **Connected Body** is an entity with no Rigidbody 2D above it and no collider, says why in the Inspector, under the joint, and in the **Logs** panel when the game runs.

## Properties every joint has

| Property | Description |
| --- | --- |
| **Connected Body** | The other body. None holds it to a point in the world. |
| **Enable Collision** | Lets the two bodies collide with each other. |
| **Auto Configure Connected Anchor** | Sets **Connected Anchor** to match **Anchor** when the joint is created. |
| **Anchor** | Where it holds its own body, in its entity's units. |
| **Connected Anchor** | Where it holds the other body, in that entity's units, or in world units with no Connected Body. |
| **Break Force** | The force that breaks it, in newtons. |
| **Break Torque** | The torque that breaks it, in newton meters. |

## Fixed Joint 2D

Welds two bodies together as they were when it was created. **Frequency** sets its stiffness in bounces per second, and 0 is fully stiff. **Damping Ratio** sets how fast any give settles, from 0 (no damping) to 1 (no bounce).

## Hinge Joint 2D

Lets two bodies turn about one point, like a door or a wheel on an axle. **Use Motor** turns it at **Motor Speed**, in degrees per second counterclockwise, with up to **Max Motor Torque** in newton meters. **Use Limits** keeps the angle between **Lower Angle** and **Upper Angle**, in degrees from the start.

## Slider Joint 2D

Lets two bodies slide along a line without rotating, like a drawer or a lift. **Angle** sets the line, in degrees counterclockwise from world X. **Use Motor** slides it at **Motor Speed**, in meters per second, with up to **Max Motor Force** in newtons. **Use Limits** keeps it between **Lower Translation** and **Upper Translation**, in meters from the start.

## Wheel Joint 2D

Holds a wheel on a car. Put the joint on the car and set **Connected Body** to the wheel. The wheel spins freely about **Connected Anchor** on a spring suspension.

| Property | Description |
| --- | --- |
| **Suspension Damping Ratio** | How fast the suspension settles, from 0 to 1. |
| **Suspension Frequency** | Suspension stiffness, in bounces per second. |
| **Suspension Angle** | Its direction, in degrees from world X. 90 is straight up. |
| **Use Motor** | Turns the wheel at **Motor Speed**, in degrees per second counterclockwise, with up to **Max Motor Torque** in newton meters. |

## Distance Joint 2D

Keeps two bodies **Distance** meters apart like a rod. **Max Distance Only** lets them come closer, like a rope. **Auto Configure Distance** sets the distance from the anchors when the joint is created.

## Spring Joint 2D

Pulls two bodies toward **Distance** meters apart with a spring. **Frequency** sets its stiffness in bounces per second, and 0 is as stiff as a rod. **Damping Ratio** sets how fast it settles, from 0 to 1. **Auto Configure Distance** works as on a Distance joint.

## When a joint breaks

A joint whose force passes **Break Force**, or whose torque passes **Break Torque**, is removed and listed in `Physics2D.JointsBroken`:

```csharp
foreach (JointBroken2D broke in context.Services.Get<Physics2D>().JointsBroken)
{
    Log.Info($"{broke.Joint} joint on {broke.Entity} broke");   // also ConnectedBody, Force and Torque
}
```

A fixed system sees joints broken in its own step, and a frame system those broken since the last frame (see [Which step a system sees](queries.md#which-step-a-system-sees)).

## See also

- [Bodies and colliders](bodies.md)
- [Contacts and queries](queries.md)
- Scripting API: [FixedJoint2D](../../api/abyss.physics2d.fixedjoint2d.md), [HingeJoint2D](../../api/abyss.physics2d.hingejoint2d.md), [SliderJoint2D](../../api/abyss.physics2d.sliderjoint2d.md), [WheelJoint2D](../../api/abyss.physics2d.wheeljoint2d.md), [DistanceJoint2D](../../api/abyss.physics2d.distancejoint2d.md), [SpringJoint2D](../../api/abyss.physics2d.springjoint2d.md), [JointBroken2D](../../api/abyss.physics2d.jointbroken2d.md)
