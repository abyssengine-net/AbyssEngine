# ChunkCollection.Enumerator

Struct in `Abyss.Core`, inside [ChunkCollection](abyss.core.chunkcollection.md), from `Abyss.Core`.

Allocation-free enumerator over [`ChunkCollection`](abyss.core.chunkcollection.md).

```csharp
public ref struct ChunkCollection.Enumerator
```

## Properties

### Current

```csharp
public readonly Chunk Current { get; }
```

The current chunk.

## Methods

### MoveNext

```csharp
public bool MoveNext()
```

Advances to the next chunk.
