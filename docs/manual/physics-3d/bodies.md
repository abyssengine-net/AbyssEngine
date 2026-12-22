# Bodies and colliders

Physics 3D makes entities fall, collide and push each other. A collider gives an entity a shape, and a Rigidbody 3D lets physics move it.

## The Physics 3D package

Physics 3D is the package `abyss.physics3d`, built on [Jolt Physics](https://github.com/jrouwe/JoltPhysics) 5.6.0. The 3D template includes it. To add it to another game, use **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). Its C# types are in `Abyss.Physics3D`.

Physics runs during Play, at the fixed rate (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)). **Stop** puts bodies back where you placed them. A unit is a meter, and gravity pulls along −Y. The same bodies, created in the same order, end in the same place on every platform.

## Rigidbody 3D

A Rigidbody 3D makes its entity a body that physics moves, made of the colliders on its entity and the entities under it. A child with its own Rigidbody 3D is a separate body, which a [joint](joints.md) can connect. Colliders with no Rigidbody 3D on or above them are ground, which physics doesn't move.

| Property | Description |
| --- | --- |
| **Type** | **Dynamic** moves by gravity, collisions and forces. **Kinematic** moves only by the velocity your code sets, and pushes dynamic bodies without being pushed. **Static** doesn't move. |
| **Use Auto Mass** | Computes **Mass** from the colliders and their **Density**. |
| **Mass** | Mass in kilograms. |
| **Gravity Scale** | Multiplies gravity. 0 is none. |
| **Linear Damping**, **Angular Damping** | Slow movement and rotation over time, as air does. |
| **Freeze** | Stops movement or rotation along world axes. Freeze rotation on X and Z to keep a character upright. |
| **Interpolate** | Draws it between the last two steps, smooth but one step behind. |
| **Collision Detection** | **Continuous** keeps fast bodies such as bullets from passing through thin ones. **Discrete** is cheaper. |
| **Linear Velocity**, **Angular Velocity** | Speed in meters per second, and rotation about each world axis in degrees per second. |

Setting a body's `Transform` from code teleports it. Only what you change moves at once: turn an interpolated body, and it is still drawn smoothly along its path.

A body under a parent is placed, turned and scaled by its parent, as it's drawn. When the parent moves, a Kinematic or Static body or a character moves with it, and a Dynamic body stays where it is in the world. Its `Transform` is then written in its parent's units.

### Move a body from code

Set the velocities from a system, or ask the `Physics3D` service for forces, impulses and moves at the next fixed step.

```csharp
Physics3D physics = context.Services.Get<Physics3D>();
physics.AddImpulse(ball, new Vector3(0f, 5f, 2f));   // a kick
physics.MovePosition(door, open);                    // a kinematic body, there after one step
```

| Method | Description |
| --- | --- |
| `AddForce`, `AddForceAtPosition` | Push for the next step, in newtons. Off the center of mass, it also turns the body. |
| `AddImpulse`, `AddImpulseAtPosition` | Change its speed instantly, in newton-seconds. |
| `AddTorque`, `AddAngularImpulse` | Turn it for the next step in newton meters, or instantly. |
| `MovePosition`, `MoveRotation` | Move or turn it over the next step, pushing what's in the way. Call them every step for a moving platform, door or lift. |

Forces and impulses move only Dynamic bodies. Push bodies from a fixed system (`[AbyssSystem(Fixed = true)]`), which runs after the physics step.

## Colliders

Every collider has these properties:

| Property | Description |
| --- | --- |
| **Is Trigger** | Makes it a [trigger](queries.md#triggers), which detects bodies without colliding. |
| **Material** | Its [Physics Material 3D](#physics-material-3d). None uses the **Default Material** of the [Physics 3D settings](#physics-3d-settings). |
| **Density** | Kilograms per cubic meter, for **Use Auto Mass**. |

Box, sphere, capsule and cylinder colliders also have an **Offset** from the entity's center. Sizes scale and rotate with the entity. A new collider fits the mesh or sprite the entity draws.

### Box Collider 3D

A box. **Size** is its width, height and depth, 1 × 1 × 1 by default.

### Sphere Collider 3D

A ball. **Radius** is 0.5 by default. It scales by the largest of the entity's scales.

### Capsule Collider 3D

A cylinder with round ends, the usual shape for a character. **Radius** is 0.5 and **Height**, ends included, is 2 by default. **Direction** is the entity axis it lies along, **Y** for upright.

### Cylinder Collider 3D

A cylinder with flat ends. It stands on an end and rolls on its side, as a barrel, a wheel or a pillar does. **Radius** is 0.5 and **Height** is 2 by default. **Direction** is the entity axis it lies along, **Y** for upright. A new one lies along the axis the drawn mesh is roundest about, so a coin stands upright and a log lies along its length.

### Mesh Collider 3D

Uses the entity's own mesh, so floors, walls and ramps collide as they're drawn. On ground and on Static or Kinematic bodies, it uses the triangles. On a Dynamic body, as a trigger or with **Convex** ticked, it uses the mesh's convex hull. A triangle collides only from its front, so something jumping up into a floor from below passes through it.

To build the shapes on import, turn on **Physics 3D** under **Baking** in the model's import settings (see [Models](../concepts/assets.md#models)). Adding a Mesh Collider 3D to a model's mesh turns it on.

A mesh your code creates gets its shape on the engine thread. To build it on your own thread, call `MeshShape3D.Prepare(data)` there and pass the shape to `physics.CreateMesh(data, shape)`. Pass `hull: true` to `Prepare` for a collider that uses the hull.

### Terrain Collider 3D

Uses the entity's own [Terrain](../graphics/terrain.md), so its hills collide as they're drawn, every height of them, and it moves, turns and scales with the entity. It works on ground and on Static or Kinematic bodies. On a Dynamic body it collides with nothing, and the Inspector says so. Its only property is **Material**.

The ground collides only from above, so something under it passes up through it. Its shape is built the first time the game steps with it, and again only when the terrain's file or **Size** changes.

## Edit Collider

1. Click **Edit Collider** in a box, sphere, capsule or cylinder collider's section.
2. In the Scene view, drag a dot to move a face or set the radius or height.

Hold Alt to keep the center in place, Shift to scale the other sizes too, or Ctrl to snap.

## Physics Material 3D

A Physics Material 3D sets how a collider slides and bounces.

1. In the Project panel, choose **Create ▸ Physics 3D ▸ Physics Material 3D**.
2. Drop it on a collider's **Material** slot.

| Property | Description |
| --- | --- |
| **Friction** | Resistance to sliding. 0 slides like ice. Default 0.4. |
| **Bounciness** | From 0 (no bounce) to 1 (bounces as high as it fell). Default 0. |

## Layers and what collides

Each collider is on its entity's layer (see [Layers](../scripting/layers.md)). To let two layers pass through each other, uncheck their pair in the **Collisions** grid of the [Physics 3D settings](#physics-3d-settings). To keep two entities apart, use `IgnoreCollision` (see [Pairs that do not meet](queries.md#pairs-that-do-not-meet)).

## Physics 3D settings

**Edit ▸ Project Settings ▸ Physics 3D** applies to every body.

| Property | Description |
| --- | --- |
| **Gravity** | Acceleration in meters per second squared. Default (0, −9.81, 0). |
| **Velocity Steps**, **Position Steps** | Solver passes per step. More keeps stacks and joints steadier and is slower. |
| **Allowed Penetration** | How far bodies may sink into each other, in meters. |
| **Default Material** | The material of colliders with none. |
| **Queries Hit Triggers** | Whether raycasts, shape casts and overlaps find triggers. |
| **Queries Start In Colliders** | Whether a cast that starts inside a collider hits it. |
| **Collisions** | Which layers collide. |

Change them from a system with `ResMut<Physics3DSettings>`. A change during Play lasts for that run only.

## See also

- [What touched and what is in the way](queries.md)
- [Joints](joints.md)
- [Characters](characters.md)
- Scripting API: [Rigidbody3D](../../api/abyss.physics3d.rigidbody3d.md), [BoxCollider3D](../../api/abyss.physics3d.boxcollider3d.md), [SphereCollider3D](../../api/abyss.physics3d.spherecollider3d.md), [CapsuleCollider3D](../../api/abyss.physics3d.capsulecollider3d.md), [CylinderCollider3D](../../api/abyss.physics3d.cylindercollider3d.md), [MeshCollider3D](../../api/abyss.physics3d.meshcollider3d.md), [TerrainCollider3D](../../api/abyss.physics3d.terraincollider3d.md), [MeshShape3D](../../api/abyss.physics3d.meshshape3d.md), [PhysicsMaterial3D](../../api/abyss.physics3d.physicsmaterial3d.md), [Physics3D](../../api/abyss.physics3d.physics3d.md), [Physics3DSettings](../../api/abyss.physics3d.physics3dsettings.md)
