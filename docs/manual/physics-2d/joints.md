# Joints

A joint connects two bodies, or one body to a point in the world, such as a door on a hinge or a wheel on a car.

## What a joint holds

A joint is a component on one of its two bodies:

- **Its own body** is the nearest Rigidbody 2D at or above its entity. When you add a joint in the editor, it adds a Rigidbody 2D if there's none.
- **Its Connected Body** is another entity with a Rigidbody 2D, or one under it. Drag it from the Hierarchy into the slot. Leave it empty to hold the body to a point in the world.

The joint is created when Play starts, or when you add it during Play. Values it computes then, such as the connected anchor, are written back to its properties.

## Properties every joint has

| Property | Description |
| --- | --- |
| **Connected Body** | The other body. None holds it to a point in the world. |
| **Enable Collision** | Lets the two bodies collide with each other. Off by default. |
| **Auto Configure Connected Anchor** | Sets **Connected Anchor** to match **Anchor** when the joint is created. On by default, except on Distance and Spring joints. |
| **Anchor** | Where it holds its own body, in its entity's units. |
| **Connected Anchor** | Where it holds the other body, in that entity's units, or in world units with no Connected Body. |
| **Break Force** | The force that breaks it, in newtons. Default **Infinity**. |
| **Break Torque** | The torque that breaks it, in newton meters. Default **Infinity**. |

## Fixed Joint 2D

Welds two bodies together as they were when it was created.

| Property | Description |
| --- | --- |
| **Damping Ratio** | How fast any give settles, from 0 (no damping) to 1 (no bounce). |
| **Frequency** | Stiffness in bounces per second. The default, 0, is fully stiff. Higher values give like a spring. |

## Hinge Joint 2D

Lets two bodies turn about one point, like a door or a wheel on an axle.

| Property | Description |
| --- | --- |
| **Use Motor** | Turns the motor on. |
| **Motor Speed** | Degrees per second counterclockwise, relative to the other body. |
| **Max Motor Torque** | The motor's maximum torque, in newton meters. |
| **Use Limits** | Turns the angle limits on. |
| **Lower Angle**, **Upper Angle** | The limits, in degrees from the starting angle, within ±178. Default 0 and 90. |

## Slider Joint 2D

Lets two bodies slide along a line without rotating, like a drawer or a lift.

| Property | Description |
| --- | --- |
| **Angle** | The slide direction, in degrees counterclockwise from world X when it's created. The line passes through **Anchor** and rotates with the connected body. |
| **Use Motor** | Turns the motor on. |
| **Motor Speed** | Meters per second. |
| **Max Motor Force** | The motor's maximum force, in newtons. |
| **Use Limits** | Turns the limits on. |
| **Lower Translation**, **Upper Translation** | The limits, in meters from the start. Default 0 and 1. |

## Wheel Joint 2D

Holds a wheel on a car. Put the joint on the car and set **Connected Body** to the wheel. The wheel spins freely about **Connected Anchor** on a spring suspension. With no wheel, the joint holds the car to the world.

| Property | Description |
| --- | --- |
| **Suspension Damping Ratio** | How fast the suspension settles, from 0 (no damping) to 1 (no bounce). Default 0.7. |
| **Suspension Frequency** | Suspension stiffness, in bounces per second. Default 2. |
| **Suspension Angle** | The suspension direction, in degrees from world X when it's created. Default 90, straight up. It rotates with the car. |
| **Use Motor** | Turns the motor on. |
| **Motor Speed** | Degrees per second counterclockwise, relative to the car. |
| **Max Motor Torque** | The motor's maximum torque, in newton meters. |

## Distance Joint 2D

Keeps two bodies a fixed distance apart like a rod, or at most that far apart like a rope.

| Property | Description |
| --- | --- |
| **Auto Configure Distance** | Sets **Distance** from the anchors when the joint is created. On by default. |
| **Distance** | The distance in meters. |
| **Max Distance Only** | Lets the bodies come closer, like a rope. |

## Spring Joint 2D

Pulls two bodies toward a distance apart with a spring.

| Property | Description |
| --- | --- |
| **Auto Configure Distance** | Sets **Distance** from the anchors when the joint is created. On by default. |
| **Distance** | The rest distance, in meters. |
| **Damping Ratio** | How fast the spring settles, from 0 (no damping) to 1 (no bounce). |
| **Frequency** | Stiffness in bounces per second. 0 is as stiff as a rod. Default 1. |

## Edit Joint

Click **Edit Joint** at the top of a joint's section, then drag the anchor dots in the Scene view. The **Connected Anchor** dot appears when **Auto Configure Connected Anchor** is off. Press Escape or click the button again to stop. Each drag is one undo step.

The selected entity's joints are drawn in light blue with their anchors, and the direction a slider or suspension moves.

## When a joint breaks

A joint breaks when, in one step, its force exceeds **Break Force** or its torque exceeds **Break Torque**. It's removed at the end of the step and listed in `Physics2D.JointsBroken`:

```csharp
Physics2D physics = context.Services.Get<Physics2D>();
foreach (JointBroken2D broke in physics.JointsBroken)
{
    Log.Info($"{broke.Joint} joint on {broke.Entity} broke, holding {broke.Force} N and {broke.Torque} N·m");
    // broke.ConnectedBody is the other body it held, or 0 for a point in the world
}
```

A fixed system sees joints broken in its own step, and a frame system those broken since the last frame (see [Which step a system sees](queries.md#which-step-a-system-sees)).

## See also

- [Bodies and colliders](bodies.md)
- [Contacts and queries](queries.md)
- Scripting API: [FixedJoint2D](../../api/abyss.physics2d.fixedjoint2d.md), [HingeJoint2D](../../api/abyss.physics2d.hingejoint2d.md), [SliderJoint2D](../../api/abyss.physics2d.sliderjoint2d.md), [WheelJoint2D](../../api/abyss.physics2d.wheeljoint2d.md), [DistanceJoint2D](../../api/abyss.physics2d.distancejoint2d.md), [SpringJoint2D](../../api/abyss.physics2d.springjoint2d.md), [JointBroken2D](../../api/abyss.physics2d.jointbroken2d.md)
