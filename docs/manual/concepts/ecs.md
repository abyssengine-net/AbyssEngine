# Entities, components and systems

Your game's state is a set of entities that carry components, and systems change it every frame. This page explains the three, and how a frame runs them.

## The model

An **entity** is an id. A **component** is a plain struct of data that an entity carries, such as a position or a health value. A **system** is a function that runs every frame over every entity with a given set of components. Components have no methods. Systems change them.

This is [Bevy](https://bevyengine.org)'s ECS. Engine components such as `Transform`, cameras and lights are Bevy types, and your C# components are stored beside them.

## Entities

In C#, an entity is a `ulong`. Its name, place, look and parent are all components. To point at another entity from a component, use an `EntityRef` field.

## Components

A component is an `unmanaged` struct of plain values, such as numbers, vectors, enums, fixed-size lists and text, and references to assets or entities. It can't hold a class, a string or an array.

Entities with the same set of components, an **archetype**, are stored together, and a system gets them a **chunk** at a time. An entity can carry any set of components, even none. Some components require another, and adding one adds the other too. The Inspector won't remove a component that another one on the entity requires. To declare components, see [C# in a game](csharp.md) and [Rust in a game](rust.md).

## Systems

A system declares which components it reads and writes, and runs over every entity that has them. A system that takes `ref Transform` and `ref Wobble` runs for every entity with both. Remove an entity's `Wobble` and the system skips it. You switch behavior on and off by the components an entity carries. To write one, see [Writing a system](csharp.md#writing-a-system).

Data that belongs to no entity, such as a score, is a **resource**, a struct the world holds once. A system reads one as `Res<T>` and writes one as `ResMut<T>`. A system that uses only resources runs once a frame.

## How a frame runs

Each frame runs in this order:

1. **Fixed steps.** Systems at a fixed rate run once for each step of the fixed clock, in Bevy's `FixedUpdate`. Each step begins with its input systems, which set the player's controls for it.
2. **Your systems**, in Bevy's `Update`.
3. **Commands.** The entities your systems spawned, changed and removed this frame are applied.
4. **Bevy's `PostUpdate`**, which works out each entity's `GlobalTransform`.
5. **Drawing.**

So a system that reads `GlobalTransform` sees world positions from the end of the previous frame. A system that throws is reported in the **Logs** panel, and the rest of the frame runs.

### The order of systems

Systems run in the order your plugins add them. `schedule.Add` returns a `SystemId`. To run one system before another, pass both ids to `schedule.RunBefore`.

### Systems at a fixed rate

Put physics, and anything that pushes on it, on the fixed rate, so it moves the same at any frame rate. Mark such a system `[AbyssSystem(Fixed = true)]`, or add it to `schedule.Fixed`. Its `context.DeltaTime` is the fixed step, a sixtieth of a second unless **Project Settings ▸ Time** says otherwise.

Every system runs on the game's time. It stops while the game is paused, and you can slow it with `world.Time.Scale`.

### One system on every core

Mark a system `[AbyssSystem(Parallel = true)]` to split its chunks across cores. The result is the same as on one thread as long as each entity's row is written only from that row. A parallel system can't record commands, draw gizmos or write resources. Do that in a separate system after it.

## Another entity's components

A system reads its own entities through its chunks. To read one other entity, such as the target an `EntityRef` field names, use `context.TryRead`. It returns `false` when the entity is gone, doesn't carry the component, or is no entity at all, as an empty `EntityRef` is:

```csharp
if (context.TryRead(turret.Target.Entity, out GlobalTransform target))
{
    Vector3 toward = target.Translation.AsVector3() - here;
}
```

`context.Write(entity, value)` writes another entity's component at once, and later systems see it as changed. It returns `false` when there's nothing to write to. Both work with your own components and with `Transform`. `GlobalTransform` can be read but not usefully written, since Bevy works it out from transforms each frame. Each is one call into the engine, about ten nanoseconds (see [Performance](../scripting/performance.md#one-call-into-the-engine)). Neither works inside a parallel system's slices, so read what a slice needs before them. Between frames, such as in a flow, use `world.TryRead` and `world.Write`.

## Changing the world

A system can't create or remove entities while it runs. It records **commands** instead, and the engine applies them after every system has run. A system declares what it may change with `structural:`, and recording a change it didn't declare is refused.

```csharp
schedule.Add("Fall", [transform.Write(), falling.Read()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Transform> transforms = chunk.GetSpan<Transform>(0);
        ReadOnlySpan<Falling> falls = chunk.GetReadOnlySpan<Falling>(1);
        ReadOnlySpan<ulong> entities = chunk.Entities;

        for (int i = 0; i < transforms.Length; i++)
        {
            transforms[i].TranslationY -= falls[i].Speed * context.DeltaTime;
            if (transforms[i].TranslationY < -3f)
            {
                context.Commands.Despawn(entities[i]);
            }
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

| Command | Description |
| --- | --- |
| `Instantiate(prefab, position, rotation)` | Makes an instance of a prefab. |
| `Spawn(archetype, count)` | Spawns entities, whose first values you write through spans. |
| `AddComponents(archetype, entities)` | Adds components. Adding one an entity has overwrites it. |
| `RemoveComponents(archetype, entity)` | Removes components. |
| `Despawn(entity)` | Removes the entity. |

Commands also set and clear an entity's parent. The ids of new entities are available right away, so you can record more commands for them in the same frame.

A spawned component starts zeroed, or at its field initializers. A zeroed `Transform` has zero scale, so fill a spawn batch's transforms with `Transform.Identity`.

## In the Scripting API

- [World](../../api/abyss.core.world.md): the entities, components and resources a game has.
- [Schedule](../../api/abyss.core.schedule.md): the systems a game runs, in order.
- [SystemContext](../../api/abyss.core.systemcontext.md): what a system receives each time it runs.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md) and [StructuralAccess](../../api/abyss.core.structuralaccess.md): the changes a system records, and those it may.

## See also

- [C# in a game](csharp.md)
- [Systems and schedules](../scripting/systems.md)
- [Scenes and prefabs](scenes-and-prefabs.md)
