# Bodies and colliders

Physics 2D makes entities fall, collide and push each other. A collider gives an entity a shape, and a Rigidbody 2D lets physics move it.

## The Physics 2D package

Physics 2D is the package `abyss.physics2d`, built on [Box2D](https://box2d.org) 3.1.1. The 2D and 3D templates include it. To add it to another game, use **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). Its C# types are in `Abyss.Physics2D`.

Physics steps at the fixed rate, 60 times a second by default (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)). A unit is a meter.

## Bodies and ground

An entity with colliders and no Rigidbody 2D on it or above it is ground, and physics doesn't move it. An entity with a Rigidbody 2D is a body, made of the colliders on it and on the entities under it. A child with its own Rigidbody 2D is a separate body. To connect two bodies, use a [joint](joints.md).

## Rigidbody 2D

| Property | Description |
| --- | --- |
| **Type** | **Dynamic** moves by gravity, collisions and forces. **Kinematic** moves only by the velocity your code sets, and pushes dynamic bodies without being pushed. **Static** doesn't move. |
| **Use Auto Mass** | Computes **Mass** from the colliders' areas and **Density**. |
| **Mass** | Mass in kilograms. |
| **Gravity Scale** | Multiplies gravity. 0 is none. |
| **Linear Damping** | Slows movement over time. |
| **Angular Damping** | Slows rotation over time. |
| **Freeze Rotation** | Stops it rotating. |
| **Interpolate** | Smooths its movement between steps, one step behind. |
| **Collision Detection** | **Continuous** also checks between steps, so fast bodies don't pass through thin ones. |
| **Linear Velocity** | Velocity in meters per second. |
| **Angular Velocity** | Rotation speed in degrees per second, counterclockwise. |

Set the velocities from a system to move a Kinematic body or change a Dynamic body's speed. Setting a body's `Transform` from code teleports it. Only what you change moves at once: turn an interpolated body, and it is still drawn smoothly along its path.

A body under a parent is placed, turned and scaled by its parent, as it's drawn. When the parent moves, a Kinematic or Static body moves with it, and a Dynamic body stays where it is in the world. Its `Transform` is then written in its parent's units. A body turned about X or Y, such as a sprite turned to face the other way, keeps that turn.

### Move a body from code

Ask the `Physics2D` service for forces, impulses and moves. It applies them at the next fixed step.

```csharp
Physics2D physics = context.Services.Get<Physics2D>();

physics.AddImpulse(player, new Vector2(0f, 8f));          // a jump: mass 2 rises at 4 m/s
physics.AddForce(ship, thrust);                           // newtons, for one step
physics.MovePosition(platform, new Vector2(3f, -0.4f));   // there by the end of the next step
```

`AddForce` and `AddTorque` push for one step, so call them from a fixed system (`schedule.Fixed`) for a steady push. `AddImpulse` and `AddAngularImpulse` change the speed instantly, and `MovePosition` and `MoveRotation` move it over the next step. Outside a system, get the service with `world.Services.Get<Physics2D>()`.

## Colliders

Every collider has these properties:

| Property | Description |
| --- | --- |
| **Offset** | Its position relative to the entity's center. |
| **Is Trigger** | Makes it a [trigger](queries.md#triggers), which detects bodies without colliding. |
| **Material** | Its [Physics Material 2D](#physics-material-2d). None uses the **Default Material** of the [Physics 2D settings](#physics-2d-settings). |
| **Density** | Kilograms per square meter, for **Use Auto Mass**. |

Sizes are in the entity's units and scale with it.

### Box Collider 2D

A rectangle of **Size**. **Edge Radius** rounds its corners, growing it by that much on every side.

### Circle Collider 2D

A circle of **Radius**.

### Capsule Collider 2D

A rectangle with round ends, the usual shape for a character. **Size** includes the ends, and **Direction** puts them at the top and bottom or at the sides.

### Polygon Collider 2D

A shape of 3 to 64 **Points**, in order. **Edge Radius** rounds its corners.

### Edge Collider 2D

A line of 2 to 32 **Points** that collides from both sides, for ground outlines, slopes and ledges.

### Tilemap Collider 2D

Gives collision to the [Tilemap](../2d/tilemaps.md#collision) on its entity. It has **Is Trigger** and **Material**. One-way tiles follow a [Platform Effector 2D](#platform-effector-2d) on the entity.

## Edit Collider

To change a shape in the Scene view, click **Edit Collider** at the top of its section and drag the dots. On a polygon or an edge, click a line to add a point, or Ctrl+click a dot to delete it.

## Physics Material 2D

A Physics Material 2D sets how a collider slides and bounces.

1. In the Project panel, choose **Create ▸ Physics 2D ▸ Physics Material 2D**.
2. Drop the `.asset` file on a collider's **Material** slot.

| Property | Description |
| --- | --- |
| **Friction** | Resistance to sliding, from 0 (ice) to 1. |
| **Bounciness** | From 0 (no bounce) to 1 (bounces as high as it fell). |

## Layers and what collides

Each collider is on its entity's layer (see [Layers](../scripting/layers.md)). To let two layers pass through each other, uncheck their pair in the **Collisions** grid of the [Physics 2D settings](#physics-2d-settings). To keep two entities apart, use `IgnoreCollision` (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)).

## Platform Effector 2D

A Platform Effector 2D makes the colliders on its entity a one-way platform. Bodies land on it from above and pass through it from below and the sides.

| Property | Description |
| --- | --- |
| **Use One Way** | Collides only from its up direction. |
| **Surface Arc** | The angle around up it collides from, in degrees. 180 is the whole top. |
| **Rotational Offset** | Rotates its up direction counterclockwise, in degrees. |

To drop a character through, see [Drop through a one-way platform](characters.md#drop-through-a-one-way-platform).

## Physics 2D settings

**Edit ▸ Project Settings… ▸ Physics 2D** applies to every body.

| Property | Description |
| --- | --- |
| **Gravity** | Acceleration in meters per second squared. |
| **Sub Steps** | How many times Box2D solves each step. More is steadier and slower. |
| **Default Material** | The material of colliders with none. |
| **Queries Hit Triggers** | Whether raycasts, shape casts and overlaps find triggers. |
| **Queries Start In Colliders** | Whether a cast that starts inside a collider hits it. |
| **Collisions** | Which layers collide. |

Read them in a system as `Res<Physics2DSettings>`, or elsewhere with `world.Settings<Physics2DSettings>()` (see [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)).

## See also

- [Contacts and queries](queries.md)
- [Joints](joints.md)
- [Characters](characters.md)
- Scripting API: [Rigidbody2D](../../api/abyss.physics2d.rigidbody2d.md), [BoxCollider2D](../../api/abyss.physics2d.boxcollider2d.md), [CircleCollider2D](../../api/abyss.physics2d.circlecollider2d.md), [CapsuleCollider2D](../../api/abyss.physics2d.capsulecollider2d.md), [PolygonCollider2D](../../api/abyss.physics2d.polygoncollider2d.md), [EdgeCollider2D](../../api/abyss.physics2d.edgecollider2d.md), [TilemapCollider2D](../../api/abyss.physics2d.tilemapcollider2d.md), [PhysicsMaterial2D](../../api/abyss.physics2d.physicsmaterial2d.md), [PlatformEffector2D](../../api/abyss.physics2d.platformeffector2d.md), [Physics2D](../../api/abyss.physics2d.physics2d.md), [Physics2DSettings](../../api/abyss.physics2d.physics2dsettings.md)
