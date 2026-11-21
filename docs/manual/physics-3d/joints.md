# Joints

A joint connects two bodies, or one body to the world, such as a door on its hinges or the limbs of a ragdoll.

## What a joint holds

A joint is a component on one of its two bodies:

- **Its own body** is the nearest [Rigidbody 3D](bodies.md#rigidbody-3d) at or above its entity. When you add a joint in the editor, it adds a Rigidbody 3D if there's none.
- **Its Connected Body** is another entity with a Rigidbody 3D, or one under it. Drag it from the Hierarchy into the slot. Leave it empty to hold the body to the world.

The joint is created when Play starts. Its angles and distances count from where the bodies are then, so a hinge starts at 0 degrees and a slider at 0 meters. A joint doesn't hold a [character](characters.md), and does nothing if both its bodies are the same.

## Properties every joint has

| Property | Description |
| --- | --- |
| **Connected Body** | The other body. None holds it to the world. |
| **Enable Collision** | Lets the two bodies collide with each other. Off by default. Pairs kept apart with `IgnoreCollision` stay apart. |
| **Auto Configure Connected Anchor** | Sets **Connected Anchor** to match **Anchor** when the joint is created. On by default, except on Distance and Spring joints. |
| **Anchor** | Where it holds its own body, in its entity's units. |
| **Connected Anchor** | Where it holds the other body, in that entity's units, or in world units with no Connected Body. |
| **Break Force** | The force that breaks it, in newtons. Default **Infinity**. |
| **Break Torque** | The torque that breaks it, in newton meters. Default **Infinity**. |

## Fixed Joint 3D

Welds two bodies together as they were, such as a plank that can break off a crate. It has only the [properties every joint has](#properties-every-joint-has).

## Ball Joint 3D

Holds two bodies at one point, free to turn in every direction, like a lamp on a chain. It has only the [properties every joint has](#properties-every-joint-has). A [Ragdoll Joint 3D](#ragdoll-joint-3d) is a ball joint with limits.

## Hinge Joint 3D

Lets two bodies turn about one line, like a door or a wheel on an axle. The line passes through **Anchor** along **Axis** and rotates with the entity.

| Property | Description |
| --- | --- |
| **Axis** | The line it turns about, in its entity's units. Default up (0, 1, 0). |
| **Motor** | **Off**, **Speed** or **Target** (see [Motors](#motors)). |
| **Motor Speed** | Degrees per second, counterclockwise looking down the axis. |
| **Target Angle** | The angle the motor holds, in degrees from the start, within the limits. |
| **Motor Frequency** | How stiffly the motor holds its target, in bounces per second. Default 2. |
| **Motor Damping Ratio** | How fast the motor settles at its target, from 0 (no damping) to 1 (no bounce). Default 1. |
| **Max Motor Torque** | The motor's maximum torque, in newton meters. Default 10,000. |
| **Use Limits** | Turns the angle limits on. |
| **Lower Angle** | The lower limit, from −180 to 0 degrees. |
| **Upper Angle** | The upper limit, from 0 to 180 degrees. Default 90. |

The angle is how far its own body has turned relative to the connected one, counterclockwise looking down the axis.

## Slider Joint 3D

Lets two bodies slide along one line without rotating, like a drawer, a lift or a piston. The line passes through **Anchor** along **Axis**.

| Property | Description |
| --- | --- |
| **Axis** | The slide direction, in its entity's units. Default X. |
| **Motor** | **Off**, **Speed** or **Target** (see [Motors](#motors)). |
| **Motor Speed** | Meters per second. |
| **Target Position** | The position the motor holds, in meters from the start. |
| **Motor Frequency** | How stiffly the motor holds its target, in bounces per second. Default 2. |
| **Motor Damping Ratio** | How fast the motor settles at its target, from 0 (no damping) to 1 (no bounce). Default 1. |
| **Max Motor Force** | The motor's maximum force, in newtons. Default 10,000. |
| **Use Limits** | Turns the limits on. |
| **Lower Translation** | The lower limit, in meters, 0 or less. |
| **Upper Translation** | The upper limit, in meters, 0 or more. Default 1. |

## Distance Joint 3D

Keeps two anchors a fixed distance apart like a rod, or at most that far apart like a rope.

| Property | Description |
| --- | --- |
| **Auto Configure Distance** | Sets **Distance** from the anchors when the joint is created. On by default. |
| **Distance** | The distance in meters. |
| **Max Distance Only** | Lets the bodies come closer, like a rope. |

## Spring Joint 3D

Pulls two anchors toward a distance apart with a spring.

| Property | Description |
| --- | --- |
| **Auto Configure Distance** | Sets **Distance** from the anchors when the joint is created. On by default. |
| **Distance** | The rest distance, in meters. |
| **Damping Ratio** | How fast the spring settles, from 0 (no damping) to 1 (no bounce). Default 0. |
| **Frequency** | Stiffness in bounces per second. 0 is as stiff as a rod. Default 1. |

## Ragdoll Joint 3D

Holds a limb to what it hangs from, like a shoulder or a knee. The limb swings within a cone and twists within a range. Put the joint on the limb and set **Connected Body** to what it hangs from.

| Property | Description |
| --- | --- |
| **Axis** | The direction along the limb, which it twists about and swings around. Default up. |
| **Swing Axis** | The direction across the limb that **Swing Angle** applies to. Default X. |
| **Swing Angle** | How far it swings toward and away from **Swing Axis**, in degrees. Default 45. |
| **Swing Angle Across** | How far it swings at right angles to **Swing Axis**, in degrees. Default 45. |
| **Lower Twist**, **Upper Twist** | The twist limits, in degrees from the start. Default −30 and 30. |

The swing cone is an ellipse, so an elbow can swing far one way and hardly at all the other.

## Motors

**Motor** on a hinge or a slider sets what its motor does:

- **Off**: the joint moves only when pushed.
- **Speed**: drives it at **Motor Speed**, like a spinning wheel or a conveyor.
- **Target**: drives it to **Target Angle** or **Target Position** and holds it there like a spring, such as a door that swings open to 90 degrees.

The motor pushes no harder than **Max Motor Torque** or **Max Motor Force**. Change its properties from a system during Play and the joint follows from the next step. For example, set **Target Angle** to 0 to close the door.

## Edit Joint

Click **Edit Joint** in a joint's section to get Move handles on its anchors in the Scene view. The **Connected Anchor** handle appears when **Auto Configure Connected Anchor** is off. The handles follow the Scene view toolbar's **Local** or **Global** setting and snap like the Move tool.

The selected entity's joints are drawn in light blue with their anchors, axes, limits and cones, from where the bodies are now.

## When a joint breaks

A joint breaks when, in one step, its force exceeds **Break Force** or its torque exceeds **Break Torque**. It's removed before the next step and listed in `Physics3D.JointsBroken`:

```csharp
Physics3D physics = context.Services.Get<Physics3D>();
foreach (JointBroken3D broken in physics.JointsBroken)
{
    // broken.Entity held broken.ConnectedBody (0 for the world) until it held broken.Force newtons.
    Log.Info($"The {broken.Joint} joint on {broken.Entity} broke at {broken.Force:0} N");
}
```

A fixed system sees joints broken in its own step, and a frame system those broken since the last frame (see [Which step a system sees](queries.md#which-step-a-system-sees)).

## See also

- [Bodies and colliders](bodies.md)
- [What touched and what is in the way](queries.md)
- Scripting API: [FixedJoint3D](../../api/abyss.physics3d.fixedjoint3d.md), [BallJoint3D](../../api/abyss.physics3d.balljoint3d.md), [HingeJoint3D](../../api/abyss.physics3d.hingejoint3d.md), [SliderJoint3D](../../api/abyss.physics3d.sliderjoint3d.md), [DistanceJoint3D](../../api/abyss.physics3d.distancejoint3d.md), [SpringJoint3D](../../api/abyss.physics3d.springjoint3d.md), [RagdollJoint3D](../../api/abyss.physics3d.ragdolljoint3d.md), [JointMotor3D](../../api/abyss.physics3d.jointmotor3d.md), [JointBroken3D](../../api/abyss.physics3d.jointbroken3d.md)
