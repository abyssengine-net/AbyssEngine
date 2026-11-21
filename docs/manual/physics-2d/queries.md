# Contacts and queries

The `Physics2D` service tells your code what touched in each step and what entered triggers. You also ask it what a ray or a shape finds.

```csharp
Physics2D physics = context.Services.Get<Physics2D>();   // in a system
Physics2D same = world.Services.Get<Physics2D>();         // anywhere else
```

It reports the world as the last fixed step left it. You can call it from any system, including systems that run in parallel.

## What touched

Results name a body by the entity with its Rigidbody 2D, or by the ground entity, and a collider by its own entity (see [Bodies and colliders](bodies.md)). A hit on a cart's wheel names the cart as the body and the wheel as the collider.

| Property | Description |
| --- | --- |
| `CollisionsEntered` | Pairs of bodies that began touching, each pair once. |
| `CollisionsExited` | Pairs that stopped touching because they moved apart, one was removed, or their layers no longer collide. |
| `CollisionsStaying` | Every pair touching now. |

Triggers aren't listed here, and ground doesn't touch ground.

```csharp
foreach (Collision2D hit in physics.CollisionsEntered)
{
    if (hit.Involves(player) && hit.NormalToward(player).Y > 0.7f)   // landed on something
    {
        float impact = hit.RelativeVelocity.Length();                  // how hard, in meters a second
        ulong what = hit.Other(player);
    }
}
```

Each is a `Collision2D`:

| Member | Description |
| --- | --- |
| `A`, `B` | The two bodies, in no particular order. |
| `ColliderA`, `ColliderB` | The collider of each that touched first, or parted last. |
| `Point` | Where they met, in world space. Zero when they parted. |
| `Normal` | The unit direction from A into B. Zero when they parted. |
| `RelativeVelocity` | B's velocity relative to A where they met, in meters per second. Its length is how hard they hit. |
| `Involves(entity)` | Whether the entity is either body or collider. |
| `Other(entity)`, `OtherCollider(entity)` | The other body, or its collider. |
| `NormalToward(entity)` | The surface normal pointing into the entity, such as up for a landing. |

## Triggers

A collider with **Is Trigger** checked doesn't collide, and bodies pass through it.

| Property | Description |
| --- | --- |
| `TriggersEntered` | Bodies that went into a trigger, each once. |
| `TriggersExited` | Bodies that came out of a trigger, or were removed. |
| `TriggersStaying` | Every body inside a trigger now. |

Each is a `Trigger2D`:

| Member | Description |
| --- | --- |
| `Trigger` | The trigger's entity. |
| `Other`, `OtherCollider` | The body that went in or out, and its collider. |
| `Involves(entity)` | Whether the entity is any of those. |

A trigger finds moving and still bodies, but not its own body. A trigger on ground doesn't find other ground.

This system counts coins. It despawns each `Coin` entity with a trigger collider when something enters it.

```csharp
public struct Score
{
    public int Coins;
}

// In a plugin's Build:
World world = schedule.World;
ComponentId coin = world.Component<Coin>().Id;
ResourceType<Score> score = world.RegisterResource<Score>();
world.InsertResource(score);

schedule.Fixed.Add("Pick up coins", [], default, [score.Write()], context =>
{
    Physics2D physics = context.Services.Get<Physics2D>();
    ref Score total = ref context.ResourceMut<Score>(0).Value;
    foreach (Trigger2D entered in physics.TriggersEntered)
    {
        if (world.ComponentsOf(entered.Trigger).Contains(coin))   // check entered.Other to count only the player's
        {
            total.Coins++;
            context.Commands.Despawn(entered.Trigger);
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

## Which step a system sees

Physics 2D steps at the fixed rate, before your fixed systems, so a frame can hold no step, one or several.

- **A fixed system** (`schedule.Fixed`) sees what happened in the step just taken.
- **A frame system** sees what happened in every step since the last frame.

Either way, each event is seen once. See [Systems at a fixed rate](../concepts/ecs.md#systems-at-a-fixed-rate).

## What touches now

| Method | Description |
| --- | --- |
| `IsTouching(a, b)` | Whether two bodies touch, or one is inside the other's trigger, named by the trigger's entity. |
| `TouchingOf(entity)` | The bodies touching a body or ground, plus the triggers it's inside. For a trigger, the bodies inside it. |

```csharp
if (physics.IsTouching(player, lava))
{
    // still standing in it
}
```

## Pairs that do not meet

`IgnoreCollision` stops two entities from meeting, from the next step on. Each can be a body or one of its colliders. They don't touch, push or trigger each other, and a character moves through.

```csharp
physics.IgnoreCollision(sword, thrower);           // a thrown sword misses its thrower
physics.IgnoreCollision(sword, thrower, false);    // and meets it again
bool apart = physics.GetIgnoreCollision(sword, thrower);
```

The pair stays ignored until you pass `false` or the game stops. Queries still find both. To keep whole layers apart, use the **Collisions** grid in the [Physics 2D settings](bodies.md#physics-2d-settings).

## Raycasts

`Raycast` returns the first thing a ray hits as a `RaycastHit2D`, or null. `RaycastAll` returns every body it hits, nearest first.

```csharp
if (physics.Raycast(feet, -Vector2.UnitY, 0.1f, LayerMask.Of(Layers.Ground)) is { } ground)
{
    // ground.Entity, ground.Collider, ground.Point, ground.Normal, ground.Distance
}

RaycastHit2D[] pierced = physics.RaycastAll(muzzle, aim, 30f);   // every body it hits, the nearest first
```

The direction can be any length, but a zero direction hits nothing. Leave out the distance for no limit, and the layers for every layer. `Layers.Ground` is a constant the build writes for each layer in **Project Settings ▸ Layers** (see [Layers](../scripting/layers.md)).

A hit has the body's `Entity`, its `Collider`, the `Point`, the unit `Normal` pointing back toward the ray's start, and the `Distance` in meters.

## Shape casts

A shape cast sweeps a shape along a direction and returns the first hit, like a raycast. The shape stops `Distance` along, touching what it hit, to within half a centimeter.

```csharp
RaycastHit2D? landing = physics.CircleCast(center, 0.3f, velocity, 2f);
RaycastHit2D? slide = physics.BoxCast(center, new Vector2(1f, 0.5f), 0f, Vector2.UnitX, 3f);
RaycastHit2D? squeeze = physics.CapsuleCast(center, new Vector2(0.5f, 1f), CapsuleDirection2D.Vertical, 0f, Vector2.UnitX, 3f);
```

| Method | Description |
| --- | --- |
| `CircleCast(origin, radius, direction, distance, layers)` | A circle. |
| `BoxCast(origin, size, angle, direction, distance, layers)` | A box, rotated `angle` degrees counterclockwise. |
| `CapsuleCast(origin, size, capsuleDirection, angle, direction, distance, layers)` | A capsule sized like a Capsule Collider 2D, and rotated. |

## Overlaps

An overlap returns the bodies whose colliders are at a point, or inside or touching a shape, each once.

```csharp
ulong[] near = physics.OverlapCircle(center, 3f);
ulong[] under = physics.OverlapPoint(cursor);
ulong[] hit = physics.OverlapBox(swordTip, new Vector2(0.6f, 0.3f), facing, LayerMask.Of(Layers.Enemies));
ulong[] crowd = physics.OverlapCapsule(center, new Vector2(1f, 2f), CapsuleDirection2D.Vertical);
```

## What queries find

Queries see the world as the last step left it. An entity created or moved since then is found where the next step puts it.

- **Layers**: a query finds colliders on the layers in its mask, or on every layer. The **Collisions** grid and `IgnoreCollision` don't apply.
- **Triggers**: queries find triggers unless **Queries Hit Triggers** is off in the [Physics 2D settings](bodies.md#physics-2d-settings).
- **Starting inside**: a cast that starts inside a collider hits it at distance 0, with its normal pointing back along the cast. With **Queries Start In Colliders** off, it skips that collider, so a ray down from a body's center finds what's under the body.

## See also

- [Bodies and colliders](bodies.md)
- [Characters](characters.md)
- [Layers](../scripting/layers.md)
- Scripting API: [Physics2D](../../api/abyss.physics2d.physics2d.md), [Collision2D](../../api/abyss.physics2d.collision2d.md), [Trigger2D](../../api/abyss.physics2d.trigger2d.md), [RaycastHit2D](../../api/abyss.physics2d.raycasthit2d.md), [LayerMask](../../api/abyss.core.layermask.md)
