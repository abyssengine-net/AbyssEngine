# TakenEntities

Record struct in `Abyss.Core`, from `Abyss.Core`.

What [`World.TakeEntities`](abyss.core.world.md#takeentities) took: where the entity was, and how many went with it.

```csharp
public readonly record struct TakenEntities
```

## Constructors

### TakenEntities

```csharp
public TakenEntities(Placement Was, int Count)
```

What [`World.TakeEntities`](abyss.core.world.md#takeentities) took: where the entity was, and how many went with it.

**Parameters**

- `Was`: Where it was, which is where putting it back puts it.
- `Count`: How many entities went: it, and everything under it.

## Properties

### Was

```csharp
public Placement Was { get; init; }
```

Where it was, which is where putting it back puts it.

### Count

```csharp
public int Count { get; init; }
```

How many entities went: it, and everything under it.
