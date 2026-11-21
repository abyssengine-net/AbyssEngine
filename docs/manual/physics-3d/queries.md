# What touched and what is in the way

The `Physics3D` service tells your code what touched in each step and what entered triggers. You also ask it what a ray or a shape finds.

```csharp
Physics3D physics = context.Services.Get<Physics3D>();   // in a system
Physics3D same = world.Services.Get<Physics3D>();         // anywhere else
```

It reports the world as the last fixed step left it. You can call it from any system, including parallel ones.

## Collisions

Results name a body by the entity with its [Rigidbody 3D](bodies.md#rigidbody-3d), or by the ground entity, and a collider by its own entity. A hit on a cart's wheel names the cart as the body and the wheel as the collider.

| Property | Description |
| --- | --- |
| `CollisionsEntered` | Pairs of bodies that began touching, each pair once. |
| `CollisionsExited` | Pairs that stopped touching because they moved apart, one was removed, or their layers no longer collide. |
| `CollisionsStaying` | Every pair touching now, including new ones. |

Ground, Static and Kinematic bodies don't touch each other, so a kinematic platform passing through a wall reports nothing. A body asleep on something stays in `CollisionsStaying` until it's moved or removed.

Each is a `Collision3D`:

| Member | Description |
| --- | --- |
| `A`, `B` | The two bodies, in no particular order. |
| `ColliderA`, `ColliderB` | The collider of each that touched first, or parted last. |
| `Point` | Where they met, in world space. Zero when they parted. |
| `Normal` | The unit direction from A into B. |
| `RelativeVelocity` | B's velocity relative to A where they met, in meters per second. |
| `Impulse` | How hard they hit, in newton-seconds. Zero in `CollisionsStaying`. |
| `Involves(entity)` | Whether the entity is either body or collider. |
| `Other(entity)`, `OtherCollider(entity)` | The other body, or its collider. |
| `NormalToward(entity)` | The surface normal pointing into the entity, such as up for a landing. |

`Impulse` includes the bodies' masses, so a heavy crate counts for more than a pebble at the same speed. Use it for impact sounds and fall damage. This vase breaks when it's hit hard enough:

```csharp
[AbyssComponent]
public partial struct Vase
{
    [Tooltip("The impulse that breaks it, in newton-seconds.")]
    public float Strength = 3f;
}

// In a plugin's Build:
ComponentType<Vase> vase = world.Component<Vase>();
schedule.Add("Vases break", [vase.Read()], context =>
{
    Physics3D physics = context.Services.Get<Physics3D>();
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Vase> vases = chunk.GetReadOnlySpan<Vase>(0);
        ReadOnlySpan<ulong> entities = chunk.Entities;
        for (int row = 0; row < entities.Length; row++)
        {
            foreach (Collision3D hit in physics.CollisionsEntered)
            {
                if (hit.Involves(entities[row]) && hit.Impulse.Length() > vases[row].Strength)
                {
                    context.Commands.Despawn(entities[row]);
                    break;
                }
            }
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

## Triggers

A collider with **Is Trigger** checked doesn't collide, and bodies pass through it.

| Property | Description |
| --- | --- |
| `TriggersEntered` | Bodies that went into a trigger, each once. |
| `TriggersExited` | Bodies that came out of a trigger, or were removed. |
| `TriggersStaying` | Every body inside a trigger now. |

Each is a `Trigger3D`:

| Member | Description |
| --- | --- |
| `Trigger` | The trigger's entity. |
| `Other`, `OtherCollider` | The body that went in or out, and its collider. |
| `Involves(entity)` | Whether the entity is any of those. |

A trigger finds moving and still bodies, including sleeping ones, but not its own body or other triggers. A trigger on ground doesn't find ground or Static bodies.

```csharp
// goal and player are entities your code holds, such as from EntityRef fields.
foreach (Trigger3D entered in physics.TriggersEntered)
{
    if (entered.Trigger == goal && entered.Other == player)
    {
        // the player reached the goal
    }
}
```

## Which step a system sees

Physics 3D steps at the fixed rate, before your fixed systems, so a frame can hold no step, one or several. The entered, exited and broken lists depend on where a system runs:

- **A fixed system** (`[AbyssSystem(Fixed = true)]`) sees what happened in the step just taken.
- **A frame system** sees what happened in every step since the last frame.

Either way, each event is seen once, and systems at the same point see the same lists. See [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate).

## What touches now

| Method | Description |
| --- | --- |
| `IsTouching(a, b)` | Whether two bodies touch, or one is inside the other's trigger, named by the trigger's entity. |
| `TouchingOf(entity)` | The bodies touching a body or ground, plus the triggers it's inside. For a trigger, the bodies inside it. |

```csharp
bool onPad = physics.IsTouching(player, pressurePad);
ulong[] inZone = physics.TouchingOf(healingZone);
```

## Pairs that do not meet

`IgnoreCollision` stops two entities from meeting, from the next step on. Each can be a body or one of its colliders. They don't touch, push or trigger each other.

```csharp
physics.IgnoreCollision(sword, thrower);           // they pass through each other
physics.IgnoreCollision(sword, thrower, false);    // they meet again
bool ignored = physics.GetIgnoreCollision(sword, thrower);
```

The pair stays ignored until you pass `false` or the game stops. Queries still find both. To keep whole layers apart, use the **Collisions** grid in the [Physics 3D settings](bodies.md#physics-3d-settings).

## Raycasts

`Raycast` returns the first thing a ray hits as a `RaycastHit3D`, or null. `RaycastAll` returns every body it hits, nearest first.

```csharp
if (physics.Raycast(eye, forward, 50f, LayerMask.Of(Layers.Enemies)) is { } seen)
{
    // seen.Entity, the body; seen.Collider, its collider hit;
    // seen.Point, seen.Normal and seen.Distance
}

RaycastHit3D[] pierced = physics.RaycastAll(muzzle, aim, 30f);   // every body hit, the nearest first
```

The direction can be any length, but a zero direction hits nothing. Leave out the distance for no limit, and the layers for every layer. `Layers.Enemies` is a constant the build writes for each layer in **Project Settings ▸ Layers** (see [Layers](../scripting/layers.md)).

A hit has the body's `Entity`, its `Collider`, the `Point`, the unit `Normal` pointing back toward the ray's start, and the `Distance` in meters.

## Shape casts

A shape cast sweeps a shape along a direction and returns the first hit, like a raycast. The shape stops `Distance` along, touching what it hit.

```csharp
RaycastHit3D? landing = physics.SphereCast(feet, 0.3f, -Vector3.UnitY, 2f);
RaycastHit3D? crate = physics.BoxCast(center, new Vector3(1f, 1f, 1f), Quaternion.Identity, forward, 5f);
RaycastHit3D? room = physics.CapsuleCast(center, 0.4f, 1.8f, Quaternion.Identity, forward, 1f);
```

| Method | Description |
| --- | --- |
| `SphereCast(origin, radius, direction, distance, layers)` | A ball. |
| `BoxCast(origin, size, rotation, direction, distance, layers)` | A box, rotated by `rotation`. |
| `CapsuleCast(origin, radius, height, rotation, direction, distance, layers)` | A capsule, upright along its own Y like a Capsule Collider 3D, and rotated by `rotation`. |

## Overlaps

An overlap returns the bodies whose colliders are at a point, or inside or touching a shape, each once. You can leave out the rotation and the layers.

```csharp
ulong[] near = physics.OverlapSphere(center, 3f);
ulong[] inside = physics.OverlapBox(center, new Vector3(4f, 2f, 4f), rotation, LayerMask.Of(Layers.Enemies));
ulong[] standing = physics.OverlapCapsule(center, 0.4f, 1.8f);
ulong[] here = physics.OverlapPoint(point);
```

## What queries find

Queries see the world as the last step left it. An entity created or moved since then is found where the next step puts it.

- **Layers**: a query finds colliders on the layers in its mask, or on every layer. The **Collisions** grid and `IgnoreCollision` don't apply.
- **Triggers**: queries find triggers unless **Queries Hit Triggers** is off in the [Physics 3D settings](bodies.md#physics-3d-settings).
- **Starting inside**: a cast that starts inside a collider hits it at distance 0, with its normal pointing back along the cast. With **Queries Start In Colliders** off, it skips that collider, so a ray down from a body's center finds what's under the body.

## See also

- [Bodies and colliders](bodies.md)
- [Characters](characters.md)
- [Layers](../scripting/layers.md)
- Scripting API: [Physics3D](../../api/abyss.physics3d.physics3d.md), [Collision3D](../../api/abyss.physics3d.collision3d.md), [Trigger3D](../../api/abyss.physics3d.trigger3d.md), [RaycastHit3D](../../api/abyss.physics3d.raycasthit3d.md), [LayerMask](../../api/abyss.core.layermask.md)
