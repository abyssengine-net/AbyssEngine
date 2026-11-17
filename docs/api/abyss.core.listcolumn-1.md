# ListColumn\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

The lists of a chunk's rows, one for each, in the order of its entities.

```csharp
public readonly ref struct ListColumn<T> where T : unmanaged
```

## Type parameters

- `T`: The plain-data struct one item is.

## Properties

### Length

```csharp
public int Length { get; }
```

How many rows it has.

## Indexers

### this[]

```csharp
public DynamicList<T> this[int row] { get; }
```

The list of the row at `row`.

**Parameters**

- `row`

**Exceptions**

- `ArgumentOutOfRangeException`: The chunk has no such row.
