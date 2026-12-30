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

// In a plugin's Build:
SystemId fall = Falling.AddFall(schedule, world.Component<Velocity>(), world.Resource<Gravity>());
```

[Writing a system](../concepts/csharp.md#writing-a-system) lists the parameters a method can take. The generated `Add` also takes optional `filters`, `markChanged` and `structural`, and the attribute an optional `Name` for the Logs panel and the Profiler.

The build reports a signature the engine can't run. The method must be `static` (`ABYSS001`), in a type that's `partial` along with every type around it (`ABYSS002`), not generic (`ABYSS007`), and return nothing (`ABYSS009`). It takes a component, a resource or the context (`ABYSS008`), each component once (`ABYSS003`) and as an `unmanaged` struct (`ABYSS004`). It can't mix per-entity (`ref T`, `in T`) and per-chunk (`Span<T>`, `ReadOnlySpan<T>`) parameters (`ABYSS005`), or take a parameter of another form (`ABYSS006`). Without `[MethodImpl(MethodImplOptions.AggressiveInlining)]`, a per-entity system runs several times slower, and the build warns (`ABYSS010`).

### By hand

`schedule.Add` takes a name, the component terms, optional filters and resource terms, and a body that gets the `SystemContext`. Pass `default` for no filters, and `markChanged` and `structural` after the body. Write a system by hand when it needs entity ids or its own chunk loop.

## Queries

Each component a system reads or writes is a term in its query, such as `transform.Read()` or `transform.Write()`, on the `ComponentType<T>` from `world.Component<T>()` or `world.Transform()`.

### Filters

A filter narrows the query without giving the system a column. `With()` keeps entities that have the component, and `Without()` keeps those that don't. Pass filters to `schedule.Add` after the terms, as in `[enemy.With(), player.Without()]`, or to a generated `Add` as `filters: [player.Without()]`. No query sees an entity switched off with `world.SetActive`, anything under it, or a scene that's still loading.

### Reacting to changes

C# queries have no filter for changed or added components. To act once on something new, mark it with a component through a command, and remove the mark once it's handled.

Writing a component with a Rust type, such as `Transform`, tells Bevy it changed, so transform propagation and Rust systems with `Changed<T>` see it. The `markChanged` argument, on by default, controls this. Turn it off only when nothing in Rust watches.

### Chunks, rows and columns

`context.Chunks` has one chunk per table of entities with the same components. A chunk has `Count` rows, one per entity, and their `Entities`. `GetSpan<T>(column)` gives a written column, `GetReadOnlySpan<T>(column)` a read one, and `GetFieldView<T>(column, field)` and `GetReadOnlyFieldView<T>(column, field)` one field of a component with a Rust type (see [Components from Rust and Bevy](rust-components.md)).

Columns are numbered from 0 in term order. Filters have no column. `GetSpan` on a read column throws, and so does a `T` that isn't the component's own size. A `Chunk` is valid only while the system runs.

```csharp
schedule.Add("Remove the fallen", [health.Read()], static context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        ReadOnlySpan<Health> lives = chunk.GetReadOnlySpan<Health>(0);
        for (int row = 0; row < chunk.Count; row++)
        {
            if (lives[row].Current <= 0)
            {
                context.Commands.Despawn(chunk.Entities[row]);
            }
        }
    }
}, structural: StructuralAccess.None.AndDespawn);
```

### Resources

A generated system takes `Res<T>` to read a resource and `ResMut<T>` to write one. By hand, pass resource terms such as `score.Write()` after the filters, and reach each by index with `context.Resource<T>(i)` or `context.ResourceMut<T>(i).Value`. A system with only resources runs once a frame, and so does one that names no component and no resource, taking only the context: one that reads the devices or the messages, or only records commands.

## The order systems run in

Systems run one at a time on the engine thread, in the order they were added. Package plugins build before the game's. In one assembly, `[ExecuteAlways]` plugins build first, and the rest in no set order. To run after another plugin's systems, call `schedule.AddPlugin(new Other())` in your `Build` where they belong.

To order two systems, call `schedule.RunBefore(first, second)` or `schedule.RunAfter(second, first)`. `schedule.RunAlone(id)` makes a system a barrier. Systems added before it run before it, and those added after it run after it. A cycle throws an `InvalidOperationException` naming the systems.

## Systems at a fixed rate

A system with `Fixed = true`, or added to `schedule.Fixed`, runs once per fixed step, which can be none or several a frame. Its `context.DeltaTime` is the step. Order fixed systems among themselves with `schedule.Fixed.RunBefore`. Their commands apply after each step.

A system with `Input = true`, or added to `schedule.Input`, runs at the start of each fixed step, before every fixed system. It sets the player's controls for the step with `context.Network.SetInput`, which the step's fixed systems read from the entities the player controls (see [Inputs](../multiplayer/replication.md#inputs)). Input systems run one after another, in the order they were added, and need no component or resource of their own.

**Edit ▸ Project Settings ▸ Time** sets the **Fixed Timestep** (1/60 of a second by default), the **Maximum Allowed Timestep** one frame can advance, and the **Time Scale** at start.

Systems run on game time, so they stop while the game is paused. `world.Time` reads the clock with `DeltaTime`, `UnscaledDeltaTime` (real seconds, such as for a pause menu), `ElapsedTime`, `FixedDeltaTime`, `FixedOverstep` (how far past its last step the clock is, from 0 to 1), `InFixedStep`, `FixedSteps` (how many fixed steps the game has taken, and inside a step its own number, from 1) and `Scale`, the game speed from the next frame.

## One system on every core

`[AbyssSystem(Parallel = true)]` splits a system's chunks into slices that run on several threads. By hand, call `context.ForEachChunkParallel` with a body that takes each slice's `Chunk` and `SystemContext`. A slice has at least `minimumSlice` rows (1,024 by default).

A slice's context has its rows, `DeltaTime`, `Frame`, `Selection` and the resources the system reads. It throws for `Commands`, `Gizmos`, `ResourceMut`, `Assets`, `Scenes`, `Services`, `Events`, `Input`, `InputOf`, `Localization`, `Text`, `TextOf` and any call on the world. The build reports a parallel system that writes a resource (`ABYSS016`), touches no component (`ABYSS017`) or uses one of those (`ABYSS018`). Do that work before or after the call, or in another system.

Write each row only from its own row. For random numbers, use `GameRandom.Shared` or `GameRandom.Hash` (see [Noise and random numbers](random.md)). Slices pay off over many thousands of entities, and cost more than they save over a few hundred ([Performance](performance.md)).

## When a system fails

An exception in a system is logged, and the other systems keep running. A system that keeps throwing is logged every hundred frames. Commands it recorded before the throw still apply.

## Changing the world while it plays

A running system can't call `world.AddComponent`, `world.SetLayer` or `world.SetActive`, which move rows under its chunks. It records commands in `context.Commands`, which apply after all systems have run, in the order they were recorded. A system sees the entities that earlier systems spawn only in the next frame. Code between frames, such as a [flow](lifecycle.md), can change the world directly.

### Declaring what a system may change

Pass what a system may record as its `structural` argument, chained as in `StructuralAccess.Using(spark).AndDespawn`. Recording anything undeclared throws, and the system fails.

| Declaration | Allows |
| --- | --- |
| `StructuralAccess.None` | Nothing. This is the default. |
| `StructuralAccess.Using(a, b)` | Spawning entities of archetypes `a` and `b`, and adding or removing their components. |
| `.AndDespawn`, `.AndInstantiate`, `.AndSetMesh`, `.AndSetMaterial`, `.AndSetName` | The command of the same name. |
| `.AndReparent` | `SetParent` and `ClearParent`. |
| `.AndSetScene` | Spawning into a scene, `MoveToScene` and `LeaveScene`. |
| `.AndAnimate` | `Play`, `Stop` and `SetLayerWeight` on an animator. |
| `StructuralAccess.Everything` | Anything. |

### Spawning entities

An archetype is a set of components to spawn, add or remove. Create it once in `Build`. `Spawn(archetype, count)` returns a `SpawnBatch` with the new ids and a span for each component, in archetype order:

```csharp
Archetype spark = world.CreateArchetype(world.Transform(), world.GlobalTransform(), world.Component<Spark>());

// In a system with structural: StructuralAccess.Using(spark)
SpawnBatch sparks = context.Commands.Spawn(spark, 100);
sparks.GetSpan<Transform>(0).Fill(Transform.Identity);
sparks.GetSpan<Spark>(2).Fill(new Spark { Life = 1f });
```

The ids are usable right away. New components start with their field initializers, or zeroed, so fill transforms with `Transform.Identity`. Fill the spans before you record the next command. To draw a spawned entity, use `SetMesh`, or `Instantiate` a prefab instead (see [Instance prefabs from code](../concepts/scenes-and-prefabs.md#instance-prefabs-from-code)).

### Adding and removing components

`AddComponents(archetype, entities)` returns a `ComponentBatch` with a span for each component, one row per entity. `RemoveComponents(archetype, entity)` removes them, and `Despawn(entity)` removes an entity and everything under it.

```csharp
ComponentBatch stuns = context.Commands.AddComponents(stunned, hit);
stuns.GetSpan<Stun>(0).Fill(new Stun { Seconds = 2f });
```

Command buffers handle only components declared in C# and the engine's own, such as `Transform`. For a component from Bevy, a plugin or your crate, see [Putting one on an entity](rust-components.md#putting-one-on-an-entity).

## Events

Event lists fill once a frame, so every system sees the same events.

- [Animation events](../animation/animator.md#animation-events-in-code) come from `context.Events<T>()`, each a `Fired<T>`.
- Contacts and triggers come from the `Physics2D` and `Physics3D` services (see [What touched](../physics-2d/queries.md#what-touched) and [Collisions](../physics-3d/queries.md#collisions)).
- [Input](../input/actions.md#read-actions-in-code) comes from `context.Input`.
- [Strings](../localization/strings.md#strings-in-code) in the player's language come from `context.Localization`.

## In the Scripting API

- Systems: [Schedule](../../api/abyss.core.schedule.md), [SystemContext](../../api/abyss.core.systemcontext.md), [AbyssSystemAttribute](../../api/abyss.core.abysssystemattribute.md)
- Queries: [Chunk](../../api/abyss.core.chunk.md), [QueryFilter](../../api/abyss.core.queryfilter.md), [ComponentType\<T\>](../../api/abyss.core.componenttype-1.md)
- Commands: [StructuralAccess](../../api/abyss.core.structuralaccess.md), [CommandBuffer](../../api/abyss.core.commandbuffer.md), [SpawnBatch](../../api/abyss.core.spawnbatch.md)
- Time and events: [GameTime](../../api/abyss.core.gametime.md), [Fired\<T\>](../../api/abyss.core.fired-1.md)

## See also

- [Transforms and parents](transforms.md)
- [A game's start, flows and services](lifecycle.md)
- [Components from Rust and Bevy](rust-components.md)
- [Performance](performance.md)
