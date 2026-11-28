# Joints

A joint connects two bodies, or one body to the world, such as a door on its hinges or the limbs of a ragdoll.

## What a joint holds

A joint is a component on one of its two bodies. Its own body is the nearest [Rigidbody 3D](bodies.md#rigidbody-3d) at or above its entity.

1. Add a joint to a body with **Add Component**.
2. Drag the other body from the Hierarchy into **Connected Body**, or leave it empty to hold the body to the world.

The joint is created when Play starts, and its angles and distances count from there. A joint that can hold nothing, such as one whose **Connected Body** is an entity with no Rigidbody 3D above it and no collider, says why in the Inspector, under the joint, and in the **Logs** panel when the game runs.

A joint can hold a [character](characters.md) to a Dynamic body, such as a cart it pulls or a lantern it carries. The character drags what is joined to it at its own speed, and the joint never pulls the character back. A character joined to the world, to a Static or Kinematic body, or to another character holds nothing.

## Properties every joint has

| Property | Description |
| --- | --- |
| **Connected Body** | The other body. None holds it to the world. |
| **Enable Collision** | Lets the two bodies collide with each other. |
| **Auto Configure Connected Anchor** | Sets **Connected Anchor** to match **Anchor** when the joint is created. |
| **Anchor** | Where it holds its own body, in its entity's units. |
| **Connected Anchor** | Where it holds the other body, in that entity's units, or in world units with no Connected Body. |
| **Break Force**, **Break Torque** | The force in newtons, or the torque in newton meters, that breaks it. Default **Infinity**. |

## Fixed Joint 3D

Welds two bodies together as they were, such as a plank that can break off a crate.

## Ball Joint 3D

Holds two bodies at one point, free to turn in every direction, like a lamp on a chain.

## Hinge Joint 3D

Lets two bodies turn about a line through **Anchor** along **Axis**, like a door or a wheel on an axle. The angle counts counterclockwise looking down the axis.

| Property | Description |
| --- | --- |
| **Axis** | The line it turns about, in its entity's units. Default up. |
| **Motor** | **Off** lets the joint move only when pushed. **Speed** drives it at **Motor Speed**, like a wheel. **Target** drives it to **Target Angle** and holds it there, like a door that swings open. |
| **Motor Speed**, **Target Angle** | The motor's speed in degrees per second, or the angle it holds in degrees from the start. |
| **Motor Frequency**, **Motor Damping Ratio** | How stiffly the motor holds its target, in bounces per second, and how fast it settles, from 0 to 1 (no bounce). |
| **Max Motor Torque** | The motor's maximum torque, in newton meters. |
| **Use Limits**, **Lower Angle**, **Upper Angle** | Limit the angle, from −180 to 180 degrees. |

Change a motor's properties from a system during Play, such as **Target Angle** to 0 to close the door.

## Slider Joint 3D

Lets two bodies slide along a line through **Anchor** along **Axis**, without rotating, like a drawer or a lift. **Motor**, **Motor Frequency** and **Motor Damping Ratio** work as on a hinge, with **Target Position** in place of **Target Angle**.

| Property | Description |
| --- | --- |
| **Axis** | The slide direction, in its entity's units. Default X. |
| **Motor Speed**, **Target Position** | The motor's speed in meters per second, or the position it holds in meters from the start. |
| **Max Motor Force** | The motor's maximum force, in newtons. |
| **Use Limits**, **Lower Translation**, **Upper Translation** | Limit the slide, in meters from the start. |

## Distance Joint 3D

Keeps two anchors **Distance** meters apart like a rod. **Max Distance Only** lets them come closer, like a rope. **Auto Configure Distance** sets **Distance** from the anchors when the joint is created.

## Spring Joint 3D

Pulls two anchors toward a rest **Distance** with a spring, set as on a Distance Joint 3D. **Frequency** is its stiffness in bounces per second, where 0 is as stiff as a rod. **Damping Ratio** is how fast it settles, from 0 (no damping) to 1 (no bounce).

## Ragdoll Joint 3D

Holds a limb to what it hangs from, like a shoulder or a knee. Put the joint on the limb and set **Connected Body** to what it hangs from.

| Property | Description |
| --- | --- |
| **Axis** | The direction along the limb, which it twists about. Default up. |
| **Swing Axis** | The direction across the limb that **Swing Angle** applies to. Default X. |
| **Swing Angle**, **Swing Angle Across** | How far it swings toward **Swing Axis** and at right angles to it, in degrees. Default 45. |
| **Lower Twist**, **Upper Twist** | The twist limits, in degrees. Default −30 and 30. |

## Edit Joint

Click **Edit Joint** in a joint's section to move its anchors with handles in the Scene view. The **Connected Anchor** handle appears when **Auto Configure Connected Anchor** is off.

## When a joint breaks

A joint breaks when its force passes **Break Force** or its torque passes **Break Torque** in one step. It's removed and listed in `Physics3D.JointsBroken`:

```csharp
foreach (JointBroken3D broken in physics.JointsBroken)
{
    Log.Info($"The {broken.Joint} joint on {broken.Entity} broke at {broken.Force:0} N");
}
```

A fixed system sees joints broken in its own step (see [Which step a system sees](queries.md#which-step-a-system-sees)).

## See also

- [Bodies and colliders](bodies.md)
- [What touched and what is in the way](queries.md)
- Scripting API: [FixedJoint3D](../../api/abyss.physics3d.fixedjoint3d.md), [BallJoint3D](../../api/abyss.physics3d.balljoint3d.md), [HingeJoint3D](../../api/abyss.physics3d.hingejoint3d.md), [SliderJoint3D](../../api/abyss.physics3d.sliderjoint3d.md), [DistanceJoint3D](../../api/abyss.physics3d.distancejoint3d.md), [SpringJoint3D](../../api/abyss.physics3d.springjoint3d.md), [RagdollJoint3D](../../api/abyss.physics3d.ragdolljoint3d.md), [JointMotor3D](../../api/abyss.physics3d.jointmotor3d.md), [JointBroken3D](../../api/abyss.physics3d.jointbroken3d.md)
