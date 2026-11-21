# Entities, components and systems

Your game's state is a set of entities that carry components, and systems change it every frame. This page explains the three, and how a frame runs them.

## The model

An **entity** is an id. A **component** is a plain struct of data that an entity carries, such as a position, a health value or a speed. A **system** is a function that runs every frame over every entity with a given set of components, reading some and writing others. Components have no methods. Systems are what change them.

This is [Bevy](https://bevyengine.org)'s ECS. Engine components such as `Transform`, cameras and lights are Bevy types, and your C# components are stored beside them. A Rust system is an ordinary Bevy system.

## Entities

In C#, an entity is a `ulong`. Its name, place and look are all components. So is its parent, Bevy's `ChildOf`, which you set through commands (see [Changing the world](#changing-the-world)).

To point at another entity from a component, use an `EntityRef` field. It shows as a slot in the Inspector.

## Components

A component is an `unmanaged` struct of plain values: numbers, booleans, vectors, enums, fixed-size lists and text, and references to assets or entities. It can't hold a class, a string or an array, because the engine stores it in memory that .NET doesn't manage.

```csharp
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Wobble
{
    [Range(0f, 2f)] public float Height;
    [Range(0f, 10f)] public float Speed;
    [HideInInspector] public float Phase;
}
```

Entities with the same set of components, an **archetype**, are stored together in one table, with a column for each component. A system gets each table's columns as a **chunk**. Adding or removing a component moves an entity to another table.

The Inspector shows components from Bevy, from packages and from your code the same way. To declare them, see [C# in a game](csharp.md) and [Rust in a game](rust.md).

### No component is required

An entity can carry any set of components, including none. Even `Transform` is optional, such as for an entity that only plays music.

The exception is Bevy's **required components**. A component can require another, and adding it adds that one too. A Rust component marked `#[require(Transform)]` brings a `Transform`, and a mesh brings what Bevy needs to draw it. The Inspector won't remove a component that another one on the entity requires.

## Systems

A system declares which components it reads and writes, and runs over every entity that has them. In C#, mark a static method `[AbyssSystem]`. In its parameters, `ref` means write and `in` means read.

```csharp
public static partial class Wobbling
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Bob(ref Transform transform, ref Wobble wobble, in SystemContext context)
    {
        wobble.Phase = (wobble.Phase + (wobble.Speed * context.DeltaTime)) % MathF.Tau;
        transform.TranslationY = wobble.Height * MathF.Sin(wobble.Phase);
    }
}
```

This system runs for every entity with both a `Transform` and a `Wobble`. An entity that loses its `Wobble` stops bobbing, and one that gains it starts. You switch behavior on and off by the components an entity carries.

A system can also filter entities without reading the components, such as entities that have a `Player` or lack an `Enemy`. Plugins add systems to the game (see [Plugins](csharp.md#plugins)).

## Resources

Data that belongs to no entity, such as a score or a clock, is a **resource**, a struct the world holds once. A system reads one as `Res<T>` and writes one as `ResMut<T>`. A system that uses only resources runs once a frame.

```csharp
[AbyssSystem]
private static void Count(ResMut<Score> score, in SystemContext context)
{
    score.Value.Seconds += context.DeltaTime;
}
```

Project settings declared in code are resources too. When you stop the game in the editor, resources go back to their values at Play, along with every entity.

## How a frame runs

Each frame runs in this order:

1. **Fixed steps.** Systems at a fixed rate run once for each step of the fixed clock, in Bevy's `FixedUpdate`. That's zero, one or several steps a frame.
2. **Your systems**, in Bevy's `Update`. Code waiting in an `await` resumes just before them.
3. **Commands.** The entities your systems spawned, changed and removed this frame are applied.
4. **Bevy's `PostUpdate`**, which works out each entity's `GlobalTransform` from its `Transform` and its parents'.
5. **Drawing.**

So a system that reads `GlobalTransform` sees world positions from the end of the previous frame.

### The order of systems

Systems run in the order your plugins add them. If one must come before another, add an order:

```csharp
SystemId input = schedule.Add("Read input", [player.Write()], ReadInput);
SystemId move = schedule.Add("Move", [transform.Write(), player.Read()], Move);
schedule.RunBefore(input, move);
```

Orders that contradict each other are an error when the schedule is built, naming the systems in the cycle.

C# systems run one after another on the engine thread. Bevy runs Rust systems on its own multithreaded executor.

### Systems at a fixed rate

Physics, and anything that pushes on it, should move the same at 30 frames a second as at 144. Mark such a system `[AbyssSystem(Fixed = true)]`, or add it to `schedule.Fixed`. Its `context.DeltaTime` is the fixed step, a sixtieth of a second unless **Project Settings ▸ Time** says otherwise.

Every system runs on the game's time. It stops while the game is paused, and you can slow it with `world.Time.Scale`. It advances at most the **Maximum Allowed Timestep** in one frame, so a slow frame isn't followed by a burst of catch-up steps.

### One system on every core

Mark a system `[AbyssSystem(Parallel = true)]` to split its chunks across cores. The result is the same as on one thread, as long as each entity's row is written only from that row. A parallel system can't record commands, draw gizmos or write resources. Do that in a separate system after it.

### A failing system doesn't stop the frame

A system that throws is reported in the **Logs** panel, and the rest of the frame runs. One that throws every frame is reported in full once, then in one line every hundred failures.

## Changing the world

A system can't create or remove entities while it runs. It records **commands** instead, and the engine applies them after every system in the schedule has run, in the order the systems ran.

A system declares what it may change with `structural:`. Recording a change it didn't declare is refused at the call.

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

`context.Commands` can:

- Instantiate a prefab with `Instantiate(prefab, position, rotation)`. This is the usual way to create something the player sees.
- Spawn many entities of an archetype with `Spawn(archetype, count)`, and write their first values through spans.
- Add and remove components with `AddComponents(archetype, entities)` and `RemoveComponents(archetype, entity)`. Adding a component an entity has overwrites it, and removing one it lacks does nothing.
- Despawn an entity, and set or clear its parent.

The ids of new entities are available right away, so you can record more commands for them in the same frame:

```csharp
ulong pyramid = context.Commands.Instantiate(prefab, where, Quaternion.Identity);
ComponentBatch given = context.Commands.AddComponents(fall, [pyramid]);
given.GetSpan<Falling>(0)[0] = new Falling { Speed = 3f };
```

If another system destroys an entity in the same frame, commands for it are skipped.

A spawned component starts zeroed, or at its field initializers. A zeroed `Transform` has zero scale, so fill a spawn batch's transforms with `Transform.Identity`.

## Data and behavior kept apart

Nothing calls into a component. A system updates every entity that qualifies in one loop over packed memory. In practice:

- An entity that can bob and burn carries `Wobble` and `Burning`, and two separate systems handle them. There's no class hierarchy to design.
- Every change comes from a named system, which the Profiler times and the Logs panel names when it fails.
- Editor-only behavior, such as a line drawn over the Scene panel for a selected entity, is a system in an `[EditorOnly]` plugin.

## In the Scripting API

- [World](../../api/abyss.core.world.md): the entities, components and resources a game has.
- [Schedule](../../api/abyss.core.schedule.md): the systems a game runs, in order.
- [SystemContext](../../api/abyss.core.systemcontext.md): what a system receives each time it runs.
- [Chunk](../../api/abyss.core.chunk.md): one table of entities, its components as spans.
- [CommandBuffer](../../api/abyss.core.commandbuffer.md) and [StructuralAccess](../../api/abyss.core.structuralaccess.md): the changes a system records, and those it may.
- [Res\<T\>](../../api/abyss.core.res-1.md) and [ResMut\<T\>](../../api/abyss.core.resmut-1.md): a resource read and written.

## See also

- [C# in a game](csharp.md)
- [Systems and schedules](../scripting/systems.md)
- [Scenes and prefabs](scenes-and-prefabs.md)
