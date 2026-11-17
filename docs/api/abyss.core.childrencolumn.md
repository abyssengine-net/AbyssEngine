# ChildrenColumn

Struct in `Abyss.Core`, from `Abyss.Core`.

A chunk's column of `Children`: each row's, as a [`ChildrenView`](abyss.core.childrenview.md).

```csharp
public readonly ref struct ChildrenColumn
```

## Remarks

See [`Chunk.GetChildren`](abyss.core.chunk.md#getchildren).

## Properties

### Length

```csharp
public int Length { get; }
```

How many rows it has.

## Indexers

### this[]

```csharp
public ChildrenView this[int row] { get; }
```

The children of the row at `row`.

**Parameters**

- `row`

**Exceptions**

- `ArgumentOutOfRangeException`: The chunk has no such row.
