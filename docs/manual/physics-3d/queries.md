# What touched and what is in the way

The `Physics3D` service tells your code what touched in each step and what entered triggers. You also ask it what a ray or a shape finds. Get it with `context.Services.Get<Physics3D>()` in any system, or `world.Services.Get<Physics3D>()` anywhere else.

## Collisions

| Property | Description |
| --- | --- |
| `CollisionsEntered` | Pairs of bodies that began touching, each pair once. |
| `CollisionsExited` | Pairs that stopped touching, or where one was removed. |
| `CollisionsStaying` | Every pair touching now, including new ones. |

Ground, Static and Kinematic bodies don't touch each other, so a kinematic platform passing through a wall reports nothing.

Each is a `Collision3D`. A body is named by the entity with its [Rigidbody 3D](bodies.md#rigidbody-3d), and a collider by its own entity.

| Member | Description |
| --- | --- |
| `A`, `B`, `ColliderA`, `ColliderB` | The two bodies, in no particular order, and the collider of each that touched. |
| `Point`, `Normal` | Where they met in world space, and the unit direction from A into B. |
| `RelativeVelocity` | B's velocity relative to A, in meters per second. |
| `Impulse` | How hard they hit, in newton-seconds, counting the bodies' masses. Use it for impact sounds and fall damage. |
| `Involves(entity)` | Whether the entity is either body or collider. |
| `Other(entity)`, `OtherCollider(entity)` | The other body, or its collider. |
| `NormalToward(entity)` | The surface normal pointing into the entity, such as up for a landing. |

This breaks a vase that's hit hard enough. Despawning needs `structural: StructuralAccess.None.AndDespawn` on the system.

```csharp
foreach (Collision3D hit in physics.CollisionsEntered)
{
    if (hit.Involves(vase) && hit.Impulse.Length() > 3f)
    {
        context.Commands.Despawn(vase);
    }
}
```

## Triggers

A collider with **Is Trigger** ticked doesn't collide. It finds the bodies that pass through it, but not its own body or other triggers.

| Property | Description |
| --- | --- |
| `TriggersEntered` | Bodies that went into a trigger, each once. |
| `TriggersExited` | Bodies that came out of a trigger, or were removed. |
| `TriggersStaying` | Every body inside a trigger now. |

Each is a `Trigger3D` with the `Trigger` entity, the `Other` body that went in or out, its `OtherCollider`, and `Involves(entity)`.

## Which step a system sees

Physics steps before your fixed systems, so a frame can hold no step, one or several. A fixed system (`[AbyssSystem(Fixed = true)]`) sees what happened in the step just taken. A frame system sees every step since the last frame. Either way, each event is seen once. See [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate).

## What touches now

`IsTouching(a, b)` tells whether two bodies touch, or one is inside the other's trigger. `TouchingOf(entity)` returns the bodies touching a body or ground, plus the triggers it's inside. For a trigger, it returns the bodies inside it.

## Pairs that do not meet

`IgnoreCollision` stops two entities from touching, pushing or triggering each other, from the next step on. Each can be a body or one of its colliders.

```csharp
physics.IgnoreCollision(sword, thrower);           // they pass through each other
physics.IgnoreCollision(sword, thrower, false);    // they meet again
```

The pair stays ignored until you pass `false` or the game stops. Queries still find both.

## Raycasts

`Raycast` returns the first thing a ray hits as a `RaycastHit3D`, or null. `RaycastAll` returns every body it hits, nearest first.

```csharp
if (physics.Raycast(eye, forward, 50f, LayerMask.Of(Layers.Enemies)) is { } seen)
{
    // seen.Entity, the body; seen.Collider, its collider hit;
    // seen.Point, seen.Normal and seen.Distance
}
```

Leave out the distance for no limit, and the layers for every layer. The build writes a constant such as `Layers.Enemies` for each layer (see [Layers](../scripting/layers.md)).

## Shape casts

A shape cast sweeps a shape along a direction and returns the first hit, like a raycast.

| Method | Description |
| --- | --- |
| `SphereCast(origin, radius, direction, distance, layers)` | A ball. |
| `BoxCast(origin, size, rotation, direction, distance, layers)` | A box, rotated by `rotation`. |
| `CapsuleCast(origin, radius, height, rotation, direction, distance, layers)` | A capsule, upright along its own Y, and rotated by `rotation`. |

## Overlaps

`OverlapSphere`, `OverlapBox`, `OverlapCapsule` and `OverlapPoint` return the bodies whose colliders are at a point, or inside or touching a shape, each once. You can leave out the rotation and the layers.

```csharp
ulong[] near = physics.OverlapSphere(center, 3f, LayerMask.Of(Layers.Enemies));
```

## What queries find

Queries see the world as the last step left it. An entity created or moved since then is found where the next step puts it.

- A query finds colliders on the layers in its mask. The **Collisions** grid and `IgnoreCollision` don't apply.
- Queries find triggers unless **Queries Hit Triggers** is off in the [Physics 3D settings](bodies.md#physics-3d-settings).
- A cast that starts inside a collider hits it at distance 0. With **Queries Start In Colliders** off, it skips that collider, so a ray down from a body's center finds what's under the body.

## As a player saw it

In a networked game, a server checks a player's shot against the world as that player's screen showed it: `physics.AsSeenBy(player)` has the same queries, and finds each networked entity where the player saw it, every collider of its body with it. Nothing in the world moves. See [Hits where the player saw them](../multiplayer/replication.md#hits-where-the-player-saw-them).

```csharp
if (physics.AsSeenBy(shooter).Raycast(muzzle, aim, 100f) is { } hit)
{
    // hit.Entity was under the shooter's crosshair on their screen.
}
```

## See also

- [Bodies and colliders](bodies.md)
- [Characters](characters.md)
- [Layers](../scripting/layers.md)
- Scripting API: [Physics3D](../../api/abyss.physics3d.physics3d.md), [SeenPhysics3D](../../api/abyss.physics3d.seenphysics3d.md), [Collision3D](../../api/abyss.physics3d.collision3d.md), [Trigger3D](../../api/abyss.physics3d.trigger3d.md), [RaycastHit3D](../../api/abyss.physics3d.raycasthit3d.md), [LayerMask](../../api/abyss.core.layermask.md)
