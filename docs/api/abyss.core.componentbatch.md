# ComponentBatch

Struct in `Abyss.Core`, from `Abyss.Core`.

A pending change to entities that already exist, whose new component values are written through spans, laid out as a [`SpawnBatch`](abyss.core.spawnbatch.md)'s; the entities are the caller's, not a result.

```csharp
public readonly ref struct ComponentBatch
```

## Properties

### Count

```csharp
public int Count { get; }
```

Number of entities this batch changes.

## Methods

### GetSpan\<T\>

```csharp
public Span<T> GetSpan<T>(int component) where T : unmanaged
```

The values one component will take, by its index in the archetype, starting zeroed, as an add overwrites what the entity had.

**Type parameters**

- `T`

**Parameters**

- `component`
