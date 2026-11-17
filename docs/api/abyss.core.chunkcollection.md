# ChunkCollection

Struct in `Abyss.Core`, from `Abyss.Core`.

The chunks a [`ChunkCollection.Query`](abyss.core.chunkcollection.md) resolved to. Enumerate with `foreach`.

```csharp
public readonly ref struct ChunkCollection
```

## Remarks

A `ref struct`, so it cannot be stored in a field, boxed or captured: its pointers are valid only until the next resolve or structural change.

## Properties

### Length

```csharp
public int Length { get; }
```

Number of chunks. One per Bevy table matching the query.

### EntityCount

```csharp
public int EntityCount { get; }
```

Total entities across every chunk.

## Indexers

### this[]

```csharp
public Chunk this[int index] { get; }
```

Gets one chunk by index.

**Parameters**

- `index`

## Methods

### GetEnumerator

```csharp
public ChunkCollection.Enumerator GetEnumerator()
```

Returns an enumerator over the chunks.

### Dispose

```csharp
public void Dispose()
```

Releases the borrows the resolve took, when borrow checking is on.

`using var chunks = query.Resolve();` ends the borrows where the spans' scope ends. Inside a registered system it is not needed: its borrows are scoped around its whole run.
