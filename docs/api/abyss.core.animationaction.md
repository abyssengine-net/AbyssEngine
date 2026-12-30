# AnimationAction

Record struct in `Abyss.Core`, from `Abyss.Core`.

A clip played from code on an animator, as [`World.Play`](abyss.core.world.md#play) or a system's [`CommandBuffer.Play`](abyss.core.commandbuffer.md#play) gives it: what [`World.StateOf`](abyss.core.world.md#stateof-1) says how it is getting on by, and [`GameCode.Ended`](abyss.core.gamecode.md#ended) waits for the end of.

```csharp
public readonly record struct AnimationAction
```

## Constructors

### AnimationAction

```csharp
public AnimationAction(ulong Animator, ulong Id)
```

A clip played from code on an animator, as [`World.Play`](abyss.core.world.md#play) or a system's [`CommandBuffer.Play`](abyss.core.commandbuffer.md#play) gives it: what [`World.StateOf`](abyss.core.world.md#stateof-1) says how it is getting on by, and [`GameCode.Ended`](abyss.core.gamecode.md#ended) waits for the end of.

**Parameters**

- `Animator`: The animator it was played on.
- `Id`: Its id, the world's: never 0.

## Properties

### Animator

```csharp
public ulong Animator { get; init; }
```

The animator it was played on.

### Id

```csharp
public ulong Id { get; init; }
```

Its id, the world's: never 0.

### None

```csharp
public static AnimationAction None { get; }
```

No action.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no action.
