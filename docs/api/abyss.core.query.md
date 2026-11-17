# Query

Class in `Abyss.Core`, from `Abyss.Core`.

A prepared query over a fixed set of components.

```csharp
public sealed class Query : IDisposable
```

## Remarks

Resolving is a system's one boundary crossing a frame: it yields the contiguous blocks matching the query, one per Bevy table, and iteration then runs in managed code over spans into native storage.

Create a query once and reuse it: the native side keeps its scratch buffers between resolves, so a steady frame allocates nothing on either side.

## Properties

### ColumnCount

```csharp
public int ColumnCount { get; }
```

Number of components this query touches, and so of columns per chunk.

### World

```csharp
public World World { get; }
```

The world this query belongs to.

## Methods

### Resolve

```csharp
public ChunkCollection Resolve()
```

Recomputes the set of matching chunks and returns a view over them.

Call it every frame: chunks held across a structural change are what the version stamp catches.

### Release

```csharp
public void Release()
```

Releases the borrows this query holds in the world's ledger.

A no-op unless [`World.BorrowChecking`](abyss.core.world.md#borrowchecking) is on. Disposing the [`ChunkCollection`](abyss.core.chunkcollection.md) [`Query.Resolve`](abyss.core.query.md#resolve) returned calls it, hence the `using` form.

### MarkChanged

```csharp
public void MarkChanged()
```

Marks every write column in the resolved chunks as changed, so Bevy-side change detection sees what C\# wrote.

A span write bypasses Bevy's change ticks, so a system whose results Bevy systems watch through `Changed<T>` calls this after running: one pass over the tick arrays, once a frame.

### Dispose

```csharp
public void Dispose()
```

Releases the native query.
