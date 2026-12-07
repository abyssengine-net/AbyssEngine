# TweenId

Record struct in `Abyss.Core`, from `Abyss.Core`.

A tween started, as [`World.Tween`](abyss.core.world.md#tweent-1) gives it: what [`World.StateOf`](abyss.core.world.md#stateof-8) says how it is getting on by, and [`World.StopTween`](abyss.core.world.md#stoptween) and [`World.CompleteTween`](abyss.core.world.md#completetween) take.

```csharp
public readonly record struct TweenId
```

## Constructors

### TweenId

```csharp
public TweenId(ulong Value)
```

A tween started, as [`World.Tween`](abyss.core.world.md#tweent-1) gives it: what [`World.StateOf`](abyss.core.world.md#stateof-8) says how it is getting on by, and [`World.StopTween`](abyss.core.world.md#stoptween) and [`World.CompleteTween`](abyss.core.world.md#completetween) take.

**Parameters**

- `Value`: Its id, the world's: never 0.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

Its id, the world's: never 0.
