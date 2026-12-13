# AbyssSystemAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a static method as a system, so its access is derived from its signature instead of being declared again by hand.

```csharp
public sealed class AbyssSystemAttribute : Attribute
```

## Remarks

Declared by hand, access is written twice (the query terms and the body using the spans) and nothing checks they agree: declaring `position.Read()` and then writing the column is a mistake the engine cannot catch, since it trusts the declaration.

The generator recognizes parameters by ref kind and type:

| Parameter | Meaning |
| --- | --- |
| `ref T` | Write access to component `T`, one entity at a time |
| `in T` | Read access to component `T`, one entity at a time |
| `Span<T>` | Write access to component `T`, a whole chunk at a time |
| `ReadOnlySpan<T>` | Read access to component `T`, a whole chunk at a time |
| `in SystemContext` | Delta time, frame number, and the raw chunks |

Per-entity and per-chunk forms cannot be mixed in one signature: the first is a loop body and the second is the loop. For each marked method the generator emits an `Add<Name>` helper on the containing type, which registers the system with a [`Schedule`](abyss.core.schedule.md); the containing type and every type enclosing it must be `partial`.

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

Whether the system's chunks run in slices across the machine's cores, through [`SystemContext.ForEachChunkParallel`](abyss.core.systemcontext.md#foreachchunkparallel), instead of one after another on one thread.

For many independent entities that each read and write only their own row; with a few hundred, splitting the work costs more than it saves.

A parallel system may read resources (`Res<T>`) but not write them, and cannot use `context.Commands`, `Gizmos`, `Assets`, `Scenes`, `Services`, `Events` or `ResourceMut`, since each slice would write them from another thread. The generator refuses them where it can see them, and the context where it cannot; do that work in a system that runs after.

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

Whether the system runs at the game's fixed rate instead of once a frame: its generated `Add` puts it in the schedule's [`Schedule.Fixed`](abyss.core.schedule.md#fixed) systems, run once per step of the game's fixed clock with the step (a sixtieth of a second unless the project's Time settings say otherwise) as its [`SystemContext.DeltaTime`](abyss.core.systemcontext.md#deltatime).

For what must behave the same at any frame rate: forces, velocities, and anything a physics step reads or writes.

```csharp
[AbyssSystem(Fixed = true)]
[MethodImpl(MethodImplOptions.AggressiveInlining)]
private static void Fall(ref Velocity velocity, in SystemContext context)
{
    velocity.Y -= 9.81f * context.DeltaTime;
}
```

### Input

```csharp
public bool Input { get; set; }
```

Whether the system sets the players' controls for each fixed step: its generated `Add` puts it in the schedule's [`Schedule.Input`](abyss.core.schedule.md#input) systems, run at the start of each step, before the fixed systems, and the only place [`GameNetwork.SetInput`](abyss.core.gamenetwork.md#setinputt) may be called.

It reads the devices as a fixed system does, what happened since the step before, and sets a component marked [`NetInputAttribute`](abyss.core.netinputattribute.md), which the fixed systems then read from the entities the player controls.

```csharp
[AbyssSystem(Input = true)]
private static void Steer(in SystemContext context)
{
    context.Network.SetInput(new Steer
    {
        Move = context.Input.Vector(Actions.Player.Move),
        Jump = context.Input.Pressed(Actions.Player.Jump),
    });
}
```

### Predicted

```csharp
public bool Predicted { get; set; }
```

Whether the fixed system moves entities whose [`Networked.Movement`](abyss.core.networked.md#movement) is [`NetMovement.Predicted`](abyss.core.netmovement.md): on a player's machine it moves the player's own copies at once, and runs again over the steps since each time the server's state of a step comes back different. Only with [`AbyssSystemAttribute.Fixed`](abyss.core.abysssystemattribute.md#fixed).

On a player's machine it sees only the copies that player predicts, each with the input of its step; on a server, every entity it matches, as any fixed system. So it moves an entity by its [`NetInputAttribute`](abyss.core.netinputattribute.md) input and what is copied of it - its Transform and its [`ReplicatedAttribute`](abyss.core.replicatedattribute.md) components - and nothing else: what it reads of anything the server does not copy is not put right.

As it runs again, [`GameNetwork.IsReplaying`](abyss.core.gamenetwork.md#isreplaying) is true: a sound or an effect belongs in its first run alone. A networked instance a player's input makes, such as a thrown ball, is spawned with [`GameNetwork.Spawn`](abyss.core.gamenetwork.md#spawn), which builds it at once in that player's game and spawns it again in place as a step runs again.

```csharp
[AbyssSystem(Fixed = true, Predicted = true)]
private static void Move(ref Transform transform, in Steer steer, in SystemContext context)
{
    transform.Translation += new Vector3(steer.Move.X, 0f, steer.Move.Y) * 5f * context.DeltaTime;
}
```
