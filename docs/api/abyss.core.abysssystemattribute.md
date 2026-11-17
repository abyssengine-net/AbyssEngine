# AbyssSystemAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a static method as a system, so its access is derived from its signature instead of declared a second time by hand.

```csharp
public sealed class AbyssSystemAttribute : Attribute
```

## Remarks

Declared by hand, access is written twice (the query terms, and the body using the spans) and nothing checks they agree: declaring `position.Read()` and writing the column is the one mistake the engine cannot catch, as it trusts the declaration.

The generator recognizes parameters by ref kind and type:

| Parameter | Meaning |
| --- | --- |
| `ref T` | Write access to component `T`, one entity at a time |
| `in T` | Read access to component `T`, one entity at a time |
| `Span<T>` | Write access to component `T`, a whole chunk at a time |
| `ReadOnlySpan<T>` | Read access to component `T`, a whole chunk at a time |
| `in SystemContext` | Delta time, frame number, and the raw chunks |

The per-entity and per-chunk forms cannot be mixed in one signature: the first is a loop body and the second is the loop itself.

For each marked method the generator emits an `Add<Name>` helper on the containing type, which registers the system with a [`Schedule`](abyss.core.schedule.md). The containing type, and every type enclosing it, must be `partial`.

```csharp
public static partial class MovementSystems
{
    [AbyssSystem]
    private static void Integrate(ref Position position, in Velocity velocity, in SystemContext context)
    {
        position.X += velocity.X * context.DeltaTime;
    }
}

// elsewhere:
MovementSystems.AddIntegrate(schedule, position, velocity);
```

## Properties

### Name

```csharp
public string? Name { get; set; }
```

Display name for the system. Defaults to `ContainingType.MethodName`.

### Parallel

```csharp
public bool Parallel { get; set; }
```

Whether the system's chunks are run a slice at a time across the machine's cores, through [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel), rather than one after another on one thread.

For many entities that each stand alone, reading and writing only their own row. With a few hundred, handing out slices costs more than it saves.

A parallel system may read resources (`Res<T>`) but not write them, and cannot use `context.Commands`, `Gizmos`, `Assets`, `Scenes`, `Services`, `Events` or `ResourceMut`, as each slice would write them from another thread. The generator refuses them where it can see them, and the context where it cannot; do that in a system that runs after.

```csharp
[AbyssSystem(Parallel = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Integrate(ref Position position, in Velocity velocity, in SystemContext context)
{
    position.X += velocity.X * context.DeltaTime;
}
```

### Fixed

```csharp
public bool Fixed { get; set; }
```

Whether the system runs at the game's fixed rate rather than once a frame: its generated `Add` puts it in the schedule's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, run once for each step of the game's fixed clock, with the step — a sixtieth of a second unless the project's Time settings say otherwise — as its [`SystemContext.DeltaTime`](abyss.core.systemcontext.md#deltatime).

For what must move the same however fast the game draws: forces, velocities, and anything a physics step reads or writes.

```csharp
[AbyssSystem(Fixed = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Fall(ref Velocity velocity, in SystemContext context)
{
    velocity.Y -= 9.81f * context.DeltaTime;
}
```
