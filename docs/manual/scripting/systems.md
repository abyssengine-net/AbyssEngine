# Systems and schedules

A system runs each frame over the entities its query matches. If you're new to systems, start with [Entities, components and systems](../concepts/ecs.md) and [C# in a game](../concepts/csharp.md).

## Two ways to add a system

A plugin's `Build` adds systems to its schedule. Both ways return a `SystemId`, which you use to [order](#the-order-systems-run-in) systems.

### From a method's signature

Mark a static method in a `partial` type with `[AbyssSystem]`. The build generates an `Add` method for it, such as `AddFall` for `Fall`:

```csharp
public static partial class Falling
{
    [AbyssSystem(Fixed = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Fall(ref Velocity velocity, Res<Gravity> gravity, in SystemContext context)
    {
        velocity.Y -= gravity.Value.Strength * context.DeltaTime;
    }
}

// In a plugin's Build. The generated method is:
// AddFall(Schedule schedule, ComponentType<Velocity> velocity, ResourceType<Gravity> gravity,
//         ReadOnlySpan<QueryFilter> filters = default, bool? markChanged = null,
//         StructuralAccess structural = default)
SystemId fall = Falling.AddFall(schedule, world.Component<Velocity>(), world.Resource<Gravity>());
```

[Writing a system](../concepts/csharp.md#writing-a-system) lists the parameters a system method can take.

| Property | Description |
| --- | --- |
| `Name` | The name in the Logs panel and the Profiler. Defaults to the type and method, `Falling.Fall`. |
| `Fixed` | Runs the system at the [fixed rate](#systems-at-a-fixed-rate). |
| `Parallel` | Splits the loop across [several threads](#one-system-on-every-core). |

The build reports a signature the engine can't run:

| Code | Cause |
| --- | --- |
| `ABYSS001` | The method isn't `static`. |
| `ABYSS002` | The type, or a type around it, isn't `partial`. |
| `ABYSS003` | A component appears twice. |
| `ABYSS004` | A component isn't an `unmanaged` struct. |
| `ABYSS005` | Per-entity (`ref T`, `in T`) and per-chunk (`Span<T>`, `ReadOnlySpan<T>`) parameters are mixed. |
| `ABYSS006` | A parameter has an unsupported form. |
| `ABYSS007` | The method is generic. |
| `ABYSS008` | No component and no resource. |
| `ABYSS009` | The method returns a value. |
| `ABYSS010` | Warning: a per-entity system without `[MethodImpl(MethodImplOptions.AggressiveInlining)]`, which runs several times slower. |
| `ABYSS016` to `ABYSS018` | See [One system on every core](#one-system-on-every-core). |

### By hand

`schedule.Add` takes a name, the component terms and a body that gets the `SystemContext`:

```csharp
schedule.Add(name, terms, body);
schedule.Add(name, terms, filters, body);
schedule.Add(name, terms, filters, resources, body);   // pass default for no filters
```

Each form also takes `markChanged` and `structural` after the body. Write a system by hand when it needs entity ids, its own chunk loop or its own parallel slice size. When the body uses nothing from outside, make it a `static` lambda so it captures nothing.

## Queries

A query lists the components a system reads or writes, and its filters. Each component is a term, `transform.Read()` or `transform.Write()`, on the `ComponentType<T>` from `world.Component<T>()` or `world.Transform()`. `[AbyssSystem]` makes the terms from `ref` and `in`.

### Filters

A filter narrows the query by a component without giving the system its column. `With()` keeps entities that have the component, and `Without()` keeps those that don't:

```csharp
ComponentType<Player> player = world.Component<Player>();
ComponentType<Enemy> enemy = world.Component<Enemy>();

schedule.Add("Move players", [transform.Write()], [player.With()], MovePlayers);
schedule.Add("Move enemies", [transform.Write()], [enemy.With(), player.Without()], MoveEnemies);
```

Pass filters to a generated `Add` as `filters: [player.Without()]`.

No query sees an entity switched off with its Inspector header checkbox or `world.SetActive(entity, false)`, or anything under it. Entities of a scene that's still loading aren't seen either.

### Reacting to changes

C# queries have no filter for changed or added components. To act once on something new, mark it with a component through a command, and remove the mark once it's handled.

Writing a component with a Rust type, such as `Transform`, publishes Bevy's change ticks, so Bevy's transform propagation and Rust systems with `Changed<T>` see the write. The `markChanged` argument controls this and is on by default. Turning it off saves a write per entity for each written column, so do it only when nothing in Rust watches. With it off, a system that moves a `Transform` moves the entity only on the first frame.

### Chunks, rows and columns

`context.Chunks` has one chunk for each table of entities with the same components (see [Components](../concepts/ecs.md#components)).

| Member | Description |
| --- | --- |
| `Count` | The number of rows, one per entity. |
| `Entities` | Each row's entity, as a `ReadOnlySpan<ulong>`. |
| `GetSpan<T>(column)` | A written column. Writing to the span writes the component. |
| `GetReadOnlySpan<T>(column)` | A read column. `GetSpan` on a read column throws. |
| `GetFieldView<T>(column, field)` | One field of a component with a Rust type. See [Components from Rust and Bevy](rust-components.md). |

Columns are numbered from 0 in term order. Filters have no column. `T` must be the component's own size, or the call throws.

```csharp
schedule.Add("Remove the fallen", [transform.Read(), health.Read()], [player.Without()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Transform> places = chunk.GetReadOnlySpan<Transform>(0);
        ReadOnlySpan<Health> lives = chunk.GetReadOnlySpan<Health>(1);
        ReadOnlySpan<ulong> entities = chunk.Entities;

        for (int row = 0; row < chunk.Count; row++)
        {
            if (lives[row].Current <= 0 || places[row].TranslationY < -50f)
            {
                context.Commands.Despawn(entities[row]);
            }
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

`Chunk` is a `ref struct` that's valid only while the system runs. Calling `world.AddComponent`, `world.SetLayer` or `world.SetActive` during a system can move rows between tables, and the next span you ask of an older chunk throws. Commands wait until the systems have run, so they're safe.

### Resources

A generated system takes `Res<T>` to read a resource and `ResMut<T>` to write one. By hand, pass resource terms such as `score.Write()`, on the `ResourceType<T>` from `world.RegisterResource<T>()` or `world.Resource<T>()`, and reach each by its index:

```csharp
schedule.Add("Count coins", [coin.Read()], default, [score.Write()], static context =>
{
    ref Score total = ref context.ResourceMut<Score>(0).Value;
    foreach (Chunk chunk in context.Chunks)
    {
        total.Coins += chunk.Count;
    }
});
```

`context.Resource<T>(index)` reads one. A system with only resources has no chunks and runs once a frame.

## The order systems run in

Each frame runs the fixed systems once per fixed step, then the frame's systems. Systems run one at a time on the engine thread, in the order they were added. Plugins add them in the order they're built:

- Package plugins build before the game's, each after the packages it needs.
- In one assembly, `[ExecuteAlways]` plugins build first, and the rest in no set order. If your systems must run after another plugin's, call `schedule.AddPlugin(new Other())` in your `Build` where they belong.

To order two systems directly, pass their ids:

```csharp
SystemId input = Steering.AddRead(schedule, world.Component<Pilot>());
SystemId move = Steering.AddMove(schedule, world.Transform(), world.Component<Pilot>());
schedule.RunBefore(input, move);   // or schedule.RunAfter(move, input)
```

`schedule.RunAlone(id)` makes a system a barrier. Systems added before it run before it, and systems added after it run after it, whatever `RunBefore` says.

A cycle, such as A before B and B before A, makes the schedule's `Build` throw an `InvalidOperationException` naming the systems, on its next run.

## Systems at a fixed rate

A system with `Fixed = true`, or added to `schedule.Fixed`, runs once per fixed step, with the step as `context.DeltaTime`. Before its other systems, each frame runs as many steps as game time has advanced, which can be none. The first steps run after the game's first frame.

```csharp
schedule.Fixed.Add("Push", [velocity.Write(), wind.Read()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Velocity> velocities = chunk.GetSpan<Velocity>(0);
        ReadOnlySpan<Wind> winds = chunk.GetReadOnlySpan<Wind>(1);
        for (int row = 0; row < chunk.Count; row++)
        {
            velocities[row].X += winds[row].Strength * context.DeltaTime;
        }
    }
});
```

The fixed systems are a schedule of their own. Order them with `schedule.Fixed.RunBefore`. You can't order them against the frame's systems. Their commands apply after each step.

Set the clock in **Edit ▸ Project Settings ▸ Time**, saved as `settings/time.json`:

| Property | Description |
| --- | --- |
| **Fixed Timestep** | Seconds between fixed steps. The default is 1/60. |
| **Maximum Allowed Timestep** | The most game time one frame can advance, so a slow frame doesn't cause a burst of catch-up steps. |
| **Time Scale** | Game speed at start. 1 is real time and 0 is stopped. |

`world.Time` reads the clock:

| Member | Description |
| --- | --- |
| `DeltaTime` | Game seconds this frame, scaled, 0 while paused, and at most **Maximum Allowed Timestep**. In a fixed step, the step. |
| `UnscaledDeltaTime` | Real seconds this frame, such as for a pause menu. |
| `ElapsedTime` | Game seconds since the game started, or since Play in the editor. |
| `FixedDeltaTime` | The **Fixed Timestep**. |
| `FixedOverstep` | How far the clock is past its last step, from 0 to 1. Use it to draw between the last two steps' positions. |
| `InFixedStep` | Whether the fixed systems are running. |
| `Scale` | Game speed from the next frame. 0.25 is slow motion and 0 stops game time. |

All systems run on game time. They stop while the game is paused and follow `Scale`.

## One system on every core

A system's loop runs on one thread unless you set `[AbyssSystem(Parallel = true)]`, which splits its chunks into slices that run on several threads. By hand, call `ForEachChunkParallel`:

```csharp
schedule.Add("Wobble", [transform.Write(), wobble.Write()], static context =>
    context.ForEachChunkParallel(static (Chunk chunk, in SystemContext slice) =>
    {
        Span<Transform> transforms = chunk.GetSpan<Transform>(0);
        Span<Wobble> wobbles = chunk.GetSpan<Wobble>(1);
        for (int i = 0; i < transforms.Length; i++)
        {
            ref Wobble bob = ref wobbles[i];
            bob.Phase += bob.Speed * slice.DeltaTime;
            transforms[i].TranslationY = bob.Height * MathF.Sin(bob.Phase);
        }
    }));
```

Each slice is part of one chunk, with its spans starting at its first row, and has at least `minimumSlice` rows (1,024 by default). The call returns when every slice has run, and allocates nothing once warm.

A slice's context has its rows, `DeltaTime`, `Frame`, `Selection` and the resources the system reads. It throws for `Commands`, `Gizmos`, `ResourceMut`, `Assets`, `Scenes`, `Services`, `Events`, `Input`, `InputOf`, `Localization`, `Text`, `TextOf` and any call on the world. The build reports a parallel system that writes a resource (`ABYSS016`), touches no component (`ABYSS017`) or uses one of those (`ABYSS018`). Do that work before or after the call, or in the next system.

Write each row only from its own row, and the result matches a loop on one thread. For random numbers in a slice, use `GameRandom.Shared` or `GameRandom.Hash` (see [Noise and random numbers](random.md)). Slices pay off over many thousands of entities, and cost more than they save over a few hundred (see [Performance](performance.md)).

## When a system fails

An exception in a system doesn't stop the frame. The Logs panel shows it under `schedule`, and the other systems keep running:

```text
system 'Doors' threw on frame 1200: System.IndexOutOfRangeException: ...
```

A system that keeps throwing is logged in full once, then once every hundred frames until it stops:

```text
system 'Doors' has now failed 100 frames in a row: IndexOutOfRangeException: ...
```

Commands it recorded before throwing still apply. A command that fails as it applies, such as one setting a mesh that doesn't exist, counts as a failure of the system that recorded it. Flows and plugin hooks report exceptions too. See [A game's start, flows and services](lifecycle.md).

## Changing the world while it plays

A running system can't add or remove entities or components, because that would move rows under its chunks. It records commands into `context.Commands`. They apply after all systems have run, in the order the systems ran and then the order each recorded them. So a system sees component writes from earlier systems in the same frame, but the entities they spawn only in the next frame.

### Declaring what a system may change

Pass what a system may record as its `structural` argument:

| Declaration | Allows |
| --- | --- |
| `StructuralAccess.None` | Nothing. This is the default. |
| `StructuralAccess.Using(a, b)` | Spawning entities of archetypes `a` and `b`, and adding or removing their components. |
| `.AndDespawn` | `Despawn`. |
| `.AndReparent` | `SetParent` and `ClearParent`. |
| `.AndInstantiate` | `Instantiate`, an instance of a prefab. |
| `.AndSetMesh` | `SetMesh`. |
| `.AndSetMaterial` | `SetMaterial`. |
| `.AndSetScene` | Spawning into a scene, `MoveToScene` and `LeaveScene`. |
| `.AndAnimate` | `Play`, `Stop` and `SetLayerWeight` on an animator. |
| `.AndSetName` | `SetName`. |
| `StructuralAccess.Everything` | Anything. |

Chain them: `StructuralAccess.Using(spark).AndDespawn.AndSetMesh`. Recording anything undeclared throws at the call. The system fails, and the message says what it declared.

### Archetypes

An archetype is a set of components to spawn entities with, or to add or remove. Create it once in `Build`: `Archetype spark = world.CreateArchetype(world.Transform(), world.GlobalTransform(), world.Component<Spark>());`.

### Spawning entities

`Spawn(archetype, count)` returns a `SpawnBatch` with the new ids and a span for each component, in archetype order, for their first values. The ids are usable right away, so the same system can record more for them, such as a parent or a mesh.

```csharp
schedule.Add("Burst", [burst.Write()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        Span<Burst> bursts = chunk.GetSpan<Burst>(0);
        for (int row = 0; row < chunk.Count; row++)
        {
            if (!bursts[row].Ready)
            {
                continue;
            }

            bursts[row].Ready = false;
            SpawnBatch sparks = context.Commands.Spawn(spark, 100);
            sparks.GetSpan<Transform>(0).Fill(Transform.Identity);
            Span<Spark> each = sparks.GetSpan<Spark>(2);
            for (int i = 0; i < each.Length; i++)
            {
                each[i] = new Spark { Life = 1f + (0.01f * i) };
            }
        }
    }
}, structural: StructuralAccess.Using(spark));
```

New components start with their field initializers, or zeroed. A zeroed `Transform` has no size and no rotation, so fill transforms with `Transform.Identity`. Fill the spans before you record the next command, which invalidates them. `Spawn(archetype, count, scene)` spawns into a scene and also needs `.AndSetScene`.

Spawned entities are only data. Use `SetMesh` to draw one, or `Instantiate` a prefab. See [Instance prefabs from code](../concepts/scenes-and-prefabs.md#instance-prefabs-from-code).

### Adding and removing components

`AddComponents(archetype, entities)` returns a `ComponentBatch` with a span for each component, one row per entity in the order given. `RemoveComponents(archetype, entity)` removes them:

```csharp
ComponentBatch stuns = context.Commands.AddComponents(stunned, hit);
stuns.GetSpan<Stun>(0).Fill(new Stun { Seconds = 2f });

context.Commands.RemoveComponents(stunned, recovered);
```

Adding a component an entity has overwrites its value, and removing one it lacks does nothing, so you don't need to check first. Command buffers handle only components declared in C# and the engine's own, such as `Transform`. For a light or another component from Bevy, a plugin or your crate, see [Putting one on an entity](rust-components.md#putting-one-on-an-entity).

### Despawning

`Despawn(entity)` or `Despawn(entities)` removes entities and everything under them, so despawning a prefab instance's root removes the instance. Despawning an entity that's already gone does nothing, and so does any other command for it.

### Between frames

Code that runs between frames, such as a flow or a plugin hook, has the world to itself. It can apply a buffer from `world.CreateCommandBuffer()`, which may record anything, with `world.Apply(commands)`. It can also call `world.Instantiate`, `world.AddComponent` and `world.RemoveComponent`, which act right away. See [A game's start, flows and services](lifecycle.md).

## Events

Event lists fill once a frame, so every system in the frame sees the same events.

**Animation events** are `[AnimationEvent]` structs that a clip fires as it plays past them. `context.Events<T>()` returns the last frame's events of type `T` in order, each a `Fired<T>`:

```csharp
foreach (Fired<Footstep> step in context.Events<Footstep>())
{
    // step.Animator, step.Clip, step.Time, step.Weight and the struct, step.Event
}
```

A flow waits for the next one with `await flow.AnimationEvent<Footstep>(animator)`. See [Events](../animation/clips.md#events) and [Animation events in code](../animation/animator.md#animation-events-in-code).

- **Contacts and triggers** come from the physics services, `context.Services.Get<Physics2D>()` and `context.Services.Get<Physics3D>()`. See [What touched](../physics-2d/queries.md#what-touched) and [Collisions](../physics-3d/queries.md#collisions).
- **Input** comes from `context.Input`. See [Read actions in code](../input/actions.md#read-actions-in-code).
- **Strings** in the player's language come from `context.Localization`. See [Strings in code](../localization/strings.md#strings-in-code).

## In the Scripting API

- Systems: [Schedule](../../api/abyss.core.schedule.md), [SystemContext](../../api/abyss.core.systemcontext.md), [AbyssSystemAttribute](../../api/abyss.core.abysssystemattribute.md), [SystemFailure](../../api/abyss.core.systemfailure.md)
- Queries: [Chunk](../../api/abyss.core.chunk.md), [QueryTerm](../../api/abyss.core.queryterm.md), [QueryFilter](../../api/abyss.core.queryfilter.md), [ComponentType\<T\>](../../api/abyss.core.componenttype-1.md)
- Commands: [StructuralAccess](../../api/abyss.core.structuralaccess.md), [CommandBuffer](../../api/abyss.core.commandbuffer.md), [SpawnBatch](../../api/abyss.core.spawnbatch.md), [ComponentBatch](../../api/abyss.core.componentbatch.md)
- Time: [GameTime](../../api/abyss.core.gametime.md), [TimeSettings](../../api/abyss.core.timesettings.md)
- Events: [Fired\<T\>](../../api/abyss.core.fired-1.md)

## See also

- [Transforms and parents](transforms.md)
- [A game's start, flows and services](lifecycle.md)
- [Components from Rust and Bevy](rust-components.md)
- [Performance](performance.md)
