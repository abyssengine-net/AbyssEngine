# TakenReport

Record in `Abyss.Core`, from `Abyss.Core`.

What [`World.TakeEntities`](abyss.core.world.md#takeentities) keeps under one token.

```csharp
public record TakenReport
```

## Constructors

### TakenReport

```csharp
public TakenReport(IReadOnlyList<string> Unkept, IReadOnlyList<ComponentId> Components)
```

What [`World.TakeEntities`](abyss.core.world.md#takeentities) keeps under one token.

**Parameters**

- `Unkept`: The components whose values could not be kept, by name: what they held does not come back. Nothing a scene writes, and nothing a game declares from C\#, is among them.
- `Components`: Every component the entities carried, once each.

## Properties

### Unkept

```csharp
public IReadOnlyList<string> Unkept { get; init; }
```

The components whose values could not be kept, by name: what they held does not come back. Nothing a scene writes, and nothing a game declares from C\#, is among them.

### Components

```csharp
public IReadOnlyList<ComponentId> Components { get; init; }
```

Every component the entities carried, once each.
