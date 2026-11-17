# NameColumn

Struct in `Abyss.Core`, from `Abyss.Core`.

A chunk's column of `Name`: each row's, as a [`NameView`](abyss.core.nameview.md).

```csharp
public readonly ref struct NameColumn
```

## Remarks

See [`Chunk.GetNames`](abyss.core.chunk.md#getnames).

## Properties

### Length

```csharp
public int Length { get; }
```

How many rows it has.

## Indexers

### this[]

```csharp
public NameView this[int row] { get; }
```

The name of the row at `row`.

**Parameters**

- `row`

**Exceptions**

- `ArgumentOutOfRangeException`: The chunk has no such row.
