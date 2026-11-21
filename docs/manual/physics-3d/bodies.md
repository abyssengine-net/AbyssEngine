# Bodies and colliders

Physics 3D makes entities fall, collide and push each other. A collider gives an entity a shape, and a Rigidbody 3D lets physics move it.

## The Physics 3D package

Physics 3D is the package `abyss.physics3d`, built on [Jolt Physics](https://github.com/jrouwe/JoltPhysics) 5.6.0. The 3D template includes it. To add it to another game, use **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). Its C# types are in `Abyss.Physics3D`. When the game starts, the **Logs** panel shows `Physics 3D: Jolt 5.6.0`.

Physics steps at the fixed rate, 60 times a second unless you change it in **Project Settings ▸ Time** (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)). Each step writes each body's position and rotation to its `Transform`. Physics runs only during Play, and **Stop** puts bodies back where you placed them.

A unit is a meter, and gravity pulls along −Y. Jolt is built to be cross-platform deterministic. The same bodies, created in the same order, end in the same place on every platform.

## Bodies and ground

- **Ground** is an entity with colliders and no Rigidbody 3D on it or above it. Physics doesn't move it.
- **A body** is an entity with a Rigidbody 3D. It's made of the colliders on its entity and on the entities under it.
- **A child with its own Rigidbody 3D** is a separate body. To connect two bodies, use a [joint](joints.md).

A cart with child entities for its bed and wheels is one body. Floors, walls and terrain need only colliders.

## Rigidbody 3D

A Rigidbody 3D makes its entity a body that physics moves. Add it with **Add Component** in the Inspector, next to one or more colliders.

| Property | Description |
| --- | --- |
| **Type** | **Dynamic** moves by gravity, collisions and forces. **Kinematic** moves only by the velocity your code sets, and pushes dynamic bodies without being pushed. **Static** doesn't move. |
| **Use Auto Mass** | Computes **Mass** from the colliders' volumes and **Density**, shown during Play. |
| **Mass** | Mass in kilograms. Default 1. |
| **Gravity Scale** | Multiplies gravity. 0 is none and −1 falls up. Default 1. |
| **Linear Damping** | Slows movement over time, as air does. Default 0. |
| **Angular Damping** | Slows rotation over time. Default 0.05. |
| **Freeze** | Stops movement or rotation along world axes: **Position X**, **Y**, **Z** and **Rotation X**, **Y**, **Z**. |
| **Interpolate** | **Interpolate** draws it between the last two steps, smooth but one step behind. **None** draws it where the last step put it. |
| **Collision Detection** | **Continuous** also checks between steps, so small fast bodies such as bullets don't pass through thin ones. **Discrete** is cheaper. |
| **Linear Velocity** | Velocity in meters per second. |
| **Angular Velocity** | Rotation speed about each world axis, in degrees per second. |

Freeze **Rotation X** and **Z** to keep a character upright, or **Position Z** for a game on a plane. A Dynamic body frozen on every axis moves only by your code.

During Play, the velocities show what the last step left. Set them from a system to move a Kinematic body or change a Dynamic body's speed. Setting a body's `Transform` from code teleports it.

### Move a body from code

Ask the `Physics3D` service for forces, impulses and moves. It applies them at the next fixed step.

```csharp
using System.Numerics;
using Abyss.Physics3D;

Physics3D physics = context.Services.Get<Physics3D>();

physics.AddImpulse(ball, new Vector3(0f, 5f, 2f));       // a kick, at once
physics.AddForce(balloon, new Vector3(0f, 12f, 0f));     // a push for the next step
physics.AddForceAtPosition(boat, thrust, stern);         // off center, so it turns too
physics.AddTorque(wheel, new Vector3(0f, 0f, 40f));      // a turn

physics.MovePosition(door, open);                        // a kinematic body, there after one step
physics.MoveRotation(door, Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.2f));
```

| Method | Description |
| --- | --- |
| `AddForce`, `AddForceAtPosition` | Push for the next step, in newtons. Off the center of mass, it also turns the body. |
| `AddImpulse`, `AddImpulseAtPosition` | Change its speed instantly, in newton-seconds. |
| `AddTorque`, `AddAngularImpulse` | Turn it about each world axis, for the next step in newton meters, or instantly. |
| `MovePosition`, `MoveRotation` | Move or turn it over the next step, pushing what's in the way. Use them for kinematic platforms, doors and lifts. Call every step to keep it moving. |

Forces and impulses move only Dynamic bodies. Push bodies from a fixed system (`[AbyssSystem(Fixed = true)]`), which runs after the physics step. You can call `Physics3D` from any system, including parallel ones. Outside a system, get it with `world.Services.Get<Physics3D>()`.

## Colliders

Every collider has these properties:

| Property | Description |
| --- | --- |
| **Is Trigger** | Makes it a [trigger](queries.md#triggers), which detects bodies without colliding. |
| **Material** | Its [Physics Material 3D](#physics-material-3d). None uses the **Default Material** of the [Physics 3D settings](#physics-3d-settings). |
| **Density** | Kilograms per cubic meter, for **Use Auto Mass**. |

Sizes are in the entity's units and scale and rotate with it. A new collider fits the mesh or sprite the entity draws. The Scene view draws the selected entity's colliders as green wireframes, also during Play. Particles of an emitter in **World** collision mode hit them too, even while you edit (see [Particle Emitter](../effects/particle-emitter.md)).

### Box Collider 3D

A box.

| Property | Description |
| --- | --- |
| **Size** | Width, height and depth. Default 1 × 1 × 1. |
| **Offset** | Its position relative to the entity's center. |

### Sphere Collider 3D

A ball. It scales by the largest of the entity's scales.

| Property | Description |
| --- | --- |
| **Radius** | The radius. Default 0.5. |
| **Offset** | Its position relative to the entity's center. |

### Capsule Collider 3D

A cylinder with round ends, the usual shape for a character. Its radius scales by the larger of the entity's scales across it, and its height by the scale along it.

| Property | Description |
| --- | --- |
| **Radius** | The radius. Default 0.5. |
| **Height** | Length, ends included. Default 2. |
| **Direction** | The entity axis it lies along: **X**, **Y** (upright) or **Z**. |
| **Offset** | Its position relative to the entity's center. |

### Mesh Collider 3D

Uses the entity's own mesh, so floors, walls and ramps collide as they're drawn. An entity with no mesh collides with nothing, and the Inspector says so.

| Property | Description |
| --- | --- |
| **Convex** | Uses the mesh's convex hull instead of its triangles. |
| **Is Trigger** | Makes it a trigger. |
| **Material** | Its Physics Material 3D. |
| **Density** | Kilograms per cubic meter of its hull. Triangles have no mass. |

On ground and on Static or Kinematic bodies, it uses the triangles. On a Dynamic body or as a trigger, it uses the hull. The Inspector tells you when this applies, and the Scene view draws the shape physics uses. Mesh colliders of the same mesh share one shape.

#### Bake mesh shapes on import

To save building shapes when the game starts, turn on **Physics 3D** in the **Baking** section of a model's import settings (see [Models](../concepts/assets.md#models)). Adding a Mesh Collider 3D to a model's mesh turns it on. Meshes made by code, primitives and shapes baked by another Jolt version are built during Play instead.

#### Meshes made by code

A mesh your code creates or replaces gets its shape in the next physics step, on the engine thread. That takes about a millisecond for a chunk of a block world. To avoid it, build the shape on your own thread and hand both over in one call:

```csharp
// On the generation thread: the chunk's mesh data, and its collider's shape.
MeshShape3D shape = MeshShape3D.Prepare(data);

// Then, with the data and the shape built from it:
MeshId chunk = physics.CreateMesh(data, shape);
physics.UpdateMesh(chunk, changed, MeshShape3D.Prepare(changed));
```

Pass `hull: true` to `Prepare` to build the hull too, for a collider that's **Convex**, a trigger or on a Dynamic body. Once handed over, a shape belongs to Physics 3D. Call `Dispose` on one you don't hand over.

## Edit Collider

Click **Edit Collider** in a box, sphere or capsule collider's section to edit it in the Scene view:

- **Box**: drag the dot on a face to move it.
- **Sphere**: drag a dot on an axis to set the radius.
- **Capsule**: drag a dot around the middle for the radius, or at an end for the height.

Hold Alt to keep the center in place, or Shift to scale the other sizes too. Hold Ctrl, or turn on the magnet in the Scene view toolbar, to snap to the Move tool's step.

## Physics Material 3D

A Physics Material 3D sets how a collider slides and bounces. Create one with **Create ▸ Physics 3D ▸ Physics Material 3D** in the Project panel, and drop it on a collider's **Material** slot.

| Property | Description |
| --- | --- |
| **Friction** | Resistance to sliding. 0 slides like ice. Default 0.4. |
| **Bounciness** | From 0 (no bounce) to 1 (bounces as high as it fell). Default 0. |

When two colliders touch, friction is the square root of their frictions multiplied, and bounciness is the higher of the two.

## Layers and what collides

Each collider is on its entity's layer (see [Layers](../scripting/layers.md)). To let two layers pass through each other, uncheck their pair in the **Collisions** grid of the [Physics 3D settings](#physics-3d-settings). To keep two entities apart, use `IgnoreCollision` (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)).

## Physics 3D settings

**Edit ▸ Project Settings ▸ Physics 3D** applies to every body. It's saved in `settings/physics-3d.json` and included in builds.

| Property | Description |
| --- | --- |
| **Gravity** | Acceleration in meters per second squared. Default (0, −9.81, 0). |
| **Velocity Steps** | How many times each step solves velocities, from 2 to 32. More keeps stacks and joints steadier and is slower. Default 10. |
| **Position Steps** | How many times each step pushes overlaps apart, from 1 to 16. Default 2. |
| **Allowed Penetration** | How far bodies may sink into each other, in meters. Less looks more accurate, but stacks settle less easily. Default 0.005. |
| **Default Material** | The material of colliders with none. |
| **Queries Hit Triggers** | Whether raycasts, shape casts and overlaps find triggers. On by default. |
| **Queries Start In Colliders** | Whether a cast that starts inside a collider hits it. On by default. |
| **Collisions** | Which layers collide. |

Read them in a system as `Res<Physics3DSettings>`, and change them with `ResMut<Physics3DSettings>`. Changes during Play, such as lower gravity, last for that run only.

## Notes

- A triangle of a mesh collider collides only from its front, where its corners go counterclockwise. Something jumping up into a floor from below passes through it.
- A hull has at most 256 corners. For a larger mesh, the outermost corners are kept.
- A box with no depth, such as one fitted to a plane, is made 1 centimeter thick.

## See also

- [What touched and what is in the way](queries.md)
- [Joints](joints.md)
- [Characters](characters.md)
- Scripting API: [Rigidbody3D](../../api/abyss.physics3d.rigidbody3d.md), [BoxCollider3D](../../api/abyss.physics3d.boxcollider3d.md), [SphereCollider3D](../../api/abyss.physics3d.spherecollider3d.md), [CapsuleCollider3D](../../api/abyss.physics3d.capsulecollider3d.md), [MeshCollider3D](../../api/abyss.physics3d.meshcollider3d.md), [MeshShape3D](../../api/abyss.physics3d.meshshape3d.md), [PhysicsMaterial3D](../../api/abyss.physics3d.physicsmaterial3d.md), [Physics3D](../../api/abyss.physics3d.physics3d.md), [Physics3DSettings](../../api/abyss.physics3d.physics3dsettings.md)
