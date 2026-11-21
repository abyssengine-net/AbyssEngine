# Bodies and colliders

Physics 2D makes entities fall, collide and push each other. A collider gives an entity a shape, and a Rigidbody 2D lets physics move it.

## The Physics 2D package

Physics 2D is the package `abyss.physics2d`, built on [Box2D](https://box2d.org) 3.1.1. The 2D and 3D templates include it. To add it to another game, use **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). Its C# types are in `Abyss.Physics2D`.

Physics steps at the fixed rate, 60 times a second unless you change it in **Project Settings ▸ Time** (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)). Each step writes each body's X and Y position and Z rotation to its `Transform`.

A unit is a meter. At the default 100 **Pixels Per Unit**, a 64-pixel sprite is 0.64 meters across (see [Sprites](../2d/sprites.md)).

## Bodies and ground

- **Ground** is an entity with colliders and no Rigidbody 2D on it or above it. Physics doesn't move it.
- **A body** is an entity with a Rigidbody 2D. It's made of the colliders on its entity and on the entities under it.
- **A child with its own Rigidbody 2D** is a separate body. To connect two bodies, use a [joint](joints.md).

A cart with child entities for its bed and wheels is one body. The colliders of one body don't collide with each other, and ground doesn't collide with Static bodies or other ground.

## Rigidbody 2D

A Rigidbody 2D makes its entity a body that physics moves.

| Property | Description |
| --- | --- |
| **Type** | **Dynamic** moves by gravity, collisions and forces. **Kinematic** moves only by the velocity your code sets, and pushes dynamic bodies without being pushed. **Static** doesn't move. |
| **Use Auto Mass** | Computes **Mass** from the colliders' areas and **Density**. |
| **Mass** | Mass in kilograms. Default 1. |
| **Gravity Scale** | Multiplies gravity. 0 is none and −1 falls up. Default 1. |
| **Linear Damping** | Slows movement over time, as air does. Default 0. |
| **Angular Damping** | Slows rotation over time. Default 0.05. |
| **Freeze Rotation** | Stops it rotating. |
| **Interpolate** | **Interpolate** draws it between the last two steps, smooth but one step behind. **None** draws it where the last step put it. |
| **Collision Detection** | **Continuous** also checks between steps, so small fast bodies such as bullets don't pass through thin ones. **Discrete** is cheaper. |
| **Linear Velocity** | Velocity in meters per second. |
| **Angular Velocity** | Rotation speed in degrees per second, counterclockwise. |

During Play, the velocities show what the last step left. Set them from a system to move a Kinematic body or change a Dynamic body's speed. Setting a body's `Transform` from code teleports it.

### Move a body from code

Ask the `Physics2D` service for forces, impulses and moves. It applies them at the next fixed step.

```csharp
Physics2D physics = context.Services.Get<Physics2D>();

physics.AddImpulse(player, new Vector2(0f, 8f));          // a jump: mass 2 rises at 4 m/s
physics.AddForce(ship, thrust);                           // newtons, for one step
physics.AddTorque(wheel, 5f);                             // counterclockwise, for one step
physics.AddAngularImpulse(top, 1f);                       // a spin, at once
physics.MovePosition(platform, new Vector2(3f, -0.4f));   // there by the end of the next step
physics.MoveRotation(platform, 30f);                      // turned to 30 degrees over the next step
```

| Method | Description |
| --- | --- |
| `AddForce`, `AddTorque` | Push or turn for one step. For a steady push, call it every step from a fixed system (`schedule.Fixed`). |
| `AddImpulse`, `AddAngularImpulse` | Change its speed instantly. |
| `MovePosition`, `MoveRotation` | Move or turn it over the next step, pushing what's in the way. Call every step to keep it moving. `MoveRotation` turns at most 45 degrees a step. |

Calls on an entity with no Rigidbody 2D do nothing. Outside a system, such as in a flow, get the service with `world.Services.Get<Physics2D>()` (see [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)).

## Colliders

Every collider has these properties:

| Property | Description |
| --- | --- |
| **Offset** | Its position relative to the entity's center. |
| **Is Trigger** | Makes it a [trigger](queries.md#triggers), which detects bodies without colliding. |
| **Material** | Its [Physics Material 2D](#physics-material-2d). None uses the **Default Material** of the [Physics 2D settings](#physics-2d-settings). |
| **Density** | Kilograms per square meter, for **Use Auto Mass**. Edge and Tilemap colliders have none. |

Sizes are in the entity's units and scale with it. A new collider fits what the entity draws, and resizing a sprite in the editor resizes its colliders. The Scene view outlines the selected entity's colliders in green, also during Play. Particles of an emitter in **World** collision mode hit them too (see [Particle Emitter](../effects/particle-emitter.md)).

### Box Collider 2D

A rectangle.

| Property | Description |
| --- | --- |
| **Size** | Width and height. Default 1 × 1. |
| **Edge Radius** | Rounds the corners, growing the box by this much on every side. |

### Circle Collider 2D

A circle. It scales by the larger of the entity's X and Y scale.

| Property | Description |
| --- | --- |
| **Radius** | The radius. Default 0.5. |

### Capsule Collider 2D

A rectangle with round ends, the usual shape for a character.

| Property | Description |
| --- | --- |
| **Size** | Width and height, ends included. Default 0.5 × 1. |
| **Direction** | **Vertical** puts the round ends at the top and bottom, **Horizontal** at the sides. |

### Polygon Collider 2D

A convex or concave shape. It starts as a square 1 unit across.

| Property | Description |
| --- | --- |
| **Points** | 3 to 64 corners, in order. |
| **Edge Radius** | Rounds the corners. |

### Edge Collider 2D

A line that collides from both sides, for ground outlines, slopes and ledges. It starts 1 unit long.

| Property | Description |
| --- | --- |
| **Points** | 2 to 32 points, in order. |

### Tilemap Collider 2D

Gives collision to the [Tilemap](../2d/tilemaps.md) on its entity. It outlines solid tiles with one edge per straight run, so nothing catches on the seams, and it updates as the tiles change. It has **Is Trigger** and **Material**.

Set each tile's **Collision** in the Tile Palette: **Solid**, **None** or **One-Way** (from above only). Its **Shape** is **Full**, **Traced** from its art, or **Drawn** by hand. One-way tiles follow a [Platform Effector 2D](#platform-effector-2d) on the entity. Without one, they collide from within 180 degrees of the entity's up direction.

## Edit Collider

Click **Edit Collider** at the top of a collider's section to edit its shape in the Scene view:

- **Box and capsule**: drag the dot on a side to move it. Hold Shift to keep proportions, or Alt to resize around the center.
- **Circle**: drag a dot on the edge to set the radius.
- **Polygon and edge**: drag a dot to move a point, click a line to add a point, or Ctrl+click a dot to delete it.

Press Escape or click the button again to stop. Each drag is one undo step.

## Physics Material 2D

A Physics Material 2D sets how a collider slides and bounces. Create one with **Create ▸ Physics 2D ▸ Physics Material 2D** in the Project panel, and drop the `.asset` file on a collider's **Material** slot.

| Property | Description |
| --- | --- |
| **Friction** | Resistance to sliding, from 0 (ice) to 1. Default 0.4. |
| **Bounciness** | From 0 (no bounce) to 1 (bounces as high as it fell). Default 0. |

With no material and no **Default Material**, a collider has friction 0.4 and no bounce.

## Layers and what collides

Each collider is on its entity's layer (see [Layers](../scripting/layers.md)). To let two layers pass through each other, uncheck their pair in the **Collisions** grid of the [Physics 2D settings](#physics-2d-settings). To keep two entities apart, use `IgnoreCollision` (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)).

## Platform Effector 2D

A Platform Effector 2D makes the colliders on its entity a one-way platform. Bodies and characters land on it from above and pass through it from below and the sides.

| Property | Description |
| --- | --- |
| **Use One Way** | Collides only from its up direction. Off, it collides from every side. |
| **Surface Arc** | The angle around up it collides from, in degrees. 180 is the whole top. |
| **Rotational Offset** | Rotates its up direction counterclockwise, in degrees. 180 makes it collide from below. |

A body jumping up through it isn't caught halfway. The Scene view draws a selected platform's arc. To drop a character through, see [Drop through a one-way platform](characters.md#drop-through-a-one-way-platform).

## Physics 2D settings

**Edit ▸ Project Settings… ▸ Physics 2D** applies to every body. It's saved in `settings/physics-2d.json` and included in builds.

| Property | Description |
| --- | --- |
| **Gravity** | Acceleration in meters per second squared. Default (0, −9.81). |
| **Sub Steps** | How many times Box2D solves each step, from 1 to 16. More is steadier and slower. Default 4. |
| **Default Material** | The material of colliders with none. |
| **Queries Hit Triggers** | Whether raycasts, shape casts and overlaps find triggers. On by default. |
| **Queries Start In Colliders** | Whether a cast that starts inside a collider hits it. On by default. |
| **Collisions** | Which layers collide. |

Read them in a system as `Res<Physics2DSettings>`, or elsewhere with `world.Settings<Physics2DSettings>()`. Changes during Play, such as lower gravity, last for that run only (see [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)).

## Notes

- A polygon whose sides cross collides as the convex hull of its points. One with fewer than three points, or three in a line, collides with nothing.

## See also

- [Contacts and queries](queries.md)
- [Joints](joints.md)
- [Characters](characters.md)
- Scripting API: [Rigidbody2D](../../api/abyss.physics2d.rigidbody2d.md), [BoxCollider2D](../../api/abyss.physics2d.boxcollider2d.md), [CircleCollider2D](../../api/abyss.physics2d.circlecollider2d.md), [CapsuleCollider2D](../../api/abyss.physics2d.capsulecollider2d.md), [PolygonCollider2D](../../api/abyss.physics2d.polygoncollider2d.md), [EdgeCollider2D](../../api/abyss.physics2d.edgecollider2d.md), [TilemapCollider2D](../../api/abyss.physics2d.tilemapcollider2d.md), [PhysicsMaterial2D](../../api/abyss.physics2d.physicsmaterial2d.md), [PlatformEffector2D](../../api/abyss.physics2d.platformeffector2d.md), [Physics2D](../../api/abyss.physics2d.physics2d.md), [Physics2DSettings](../../api/abyss.physics2d.physics2dsettings.md)
