# SpawnBatch

Struct in `Abyss.Core`, from `Abyss.Core`.

A pending batch of new entities, whose initial component values are written through spans: a `ref struct`, as the spans die with the buffer's next recording.

```csharp
public readonly ref struct SpawnBatch
```

## Properties

### Count

```csharp
public int Count { get; }
```

Number of entities this batch creates.

### Entities

```csharp
public ReadOnlySpan<ulong> Entities { get; }
```

The ids of the entities this batch will create, available at once, so a system can name them this frame; the entities exist once the buffer applies.

## Methods

### GetSpan\<T\>

```csharp
public Span<T> GetSpan<T>(int component) where T : unmanaged
```

The initial values of one component, by its index in the archetype, starting zeroed.

**Type parameters**

- `T`

**Parameters**

- `component`
