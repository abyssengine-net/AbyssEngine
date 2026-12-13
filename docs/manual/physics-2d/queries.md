# Contacts and queries

The `Physics2D` service tells your code what touched in each step and what entered triggers. You also ask it what a ray or a shape finds. Get it with `context.Services.Get<Physics2D>()` in a system, or `world.Services.Get<Physics2D>()` anywhere else. You can call it from systems that run in parallel.

## What touched

Results name a body by the entity with its Rigidbody 2D, or by the ground entity, and a collider by its own entity (see [Bodies and colliders](bodies.md)).

`CollisionsEntered`, `CollisionsExited` and `CollisionsStaying` list the pairs of bodies that began touching, stopped touching and touch now, each pair once. Triggers aren't listed here.

```csharp
Physics2D physics = context.Services.Get<Physics2D>();
foreach (Collision2D hit in physics.CollisionsEntered)
{
    if (hit.Involves(player) && hit.NormalToward(player).Y > 0.7f)   // landed on something
    {
        float impact = hit.RelativeVelocity.Length();                  // how hard, in meters a second
        ulong what = hit.Other(player);
    }
}
```

Each is a `Collision2D` with the two bodies `A` and `B`, in no particular order, and their `ColliderA` and `ColliderB`. `Point` is where they met, `Normal` the unit direction from A into B, and `RelativeVelocity` B's velocity relative to A where they met, in meters per second. `Involves`, `Other`, `OtherCollider` and `NormalToward` answer from one entity's side.

## Triggers

A collider with **Is Trigger** checked doesn't collide, and bodies pass through it. `TriggersEntered`, `TriggersExited` and `TriggersStaying` list the bodies that went in, came out and are inside now. Each is a `Trigger2D`, with the `Trigger` entity, and the `Other` body and its `OtherCollider`.

This fixed system despawns each `Coin` entity with a trigger collider when something enters it:

```csharp
// In a plugin's Build:
ComponentId coin = world.Component<Coin>().Id;
schedule.Fixed.Add("Pick up coins", [], context =>
{
    foreach (Trigger2D entered in context.Services.Get<Physics2D>().TriggersEntered)
    {
        if (world.ComponentsOf(entered.Trigger).Contains(coin))   // check entered.Other to let only the player take it
        {
            context.Commands.Despawn(entered.Trigger);
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

## Which step a system sees

Physics 2D steps at the fixed rate, before your fixed systems. A fixed system (`schedule.Fixed`) sees what happened in the step just taken. A frame system sees what happened in every step since the last frame. Either way, each event is seen once (see [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate)).

## What touches now

`IsTouching(a, b)` returns whether two bodies touch, or one is inside the other's trigger. `TouchingOf(entity)` returns the bodies touching a body, plus the triggers it's inside, or for a trigger the bodies inside it.

## Pairs that do not meet

`IgnoreCollision` stops two entities from meeting, from the next step on, until you pass `false`. Each can be a body or one of its colliders. Queries still find both.

```csharp
physics.IgnoreCollision(sword, thrower);           // a thrown sword misses its thrower
physics.IgnoreCollision(sword, thrower, false);    // and meets it again
```

To keep whole layers apart, use the **Collisions** grid in the [Physics 2D settings](bodies.md#physics-2d-settings).

## Raycasts

`Raycast` returns the first thing a ray hits as a `RaycastHit2D`, or null. `RaycastAll` returns every body it hits, nearest first.

```csharp
if (physics.Raycast(feet, -Vector2.UnitY, 0.1f, LayerMask.Of(Layers.Ground)) is { } ground)
{
    // ground.Entity, ground.Collider, ground.Point, ground.Normal, ground.Distance
}
```

Leave out the distance for no limit, and the layers for every layer. `Layers.Ground` is a constant the build writes for each layer in **Project Settings ▸ Layers** (see [Layers](../scripting/layers.md)).

## Shape casts

A shape cast sweeps a shape along a direction and returns the first hit, like a raycast.

| Method | Description |
| --- | --- |
| `CircleCast(origin, radius, direction, distance, layers)` | A circle. |
| `BoxCast(origin, size, angle, direction, distance, layers)` | A box, rotated `angle` degrees counterclockwise. |
| `CapsuleCast(origin, size, capsuleDirection, angle, direction, distance, layers)` | A capsule sized like a Capsule Collider 2D. |

## Overlaps

An overlap returns the bodies whose colliders are at a point, or inside or touching a shape, each once.

```csharp
ulong[] near = physics.OverlapCircle(center, 3f);
ulong[] hit = physics.OverlapBox(swordTip, new Vector2(0.6f, 0.3f), facing, LayerMask.Of(Layers.Enemies));
```

`OverlapPoint` and `OverlapCapsule` work the same way.

## What queries find

Queries see the world as the last step left it.

- A query finds colliders on the layers in its mask. The **Collisions** grid and `IgnoreCollision` don't apply.
- Queries find triggers unless **Queries Hit Triggers** is off in the [Physics 2D settings](bodies.md#physics-2d-settings).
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
- Scripting API: [Physics2D](../../api/abyss.physics2d.physics2d.md), [SeenPhysics2D](../../api/abyss.physics2d.seenphysics2d.md), [Collision2D](../../api/abyss.physics2d.collision2d.md), [Trigger2D](../../api/abyss.physics2d.trigger2d.md), [RaycastHit2D](../../api/abyss.physics2d.raycasthit2d.md), [LayerMask](../../api/abyss.core.layermask.md)
