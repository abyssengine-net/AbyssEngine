# FieldView\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

One field of every row in a chunk, reached at the offset the engine reported, to read and write.

```csharp
public readonly ref struct FieldView<T> where T : unmanaged
```

## Remarks

A `ref struct`, as [`Chunk`](abyss.core.chunk.md) is: its pointer is valid only until the next resolve or structural change. [`Chunk.GetFieldView`](abyss.core.chunk.md#getfieldviewt) gives one only for a column asked for with `Write()`; a column read is viewed through [`ReadOnlyFieldView<T>`](abyss.core.readonlyfieldview-1.md).

**Strided:** a column holds whole components back to back, so one field's values are `Stride` bytes apart and cannot be a `Span<T>`. For components C\# declares, [`Chunk.GetSpan`](abyss.core.chunk.md#getspant) is the right call.

An array field (`[f32; 3]`) is addressed as `view[row, element]`; a scalar as `view[row]`.

## Type parameters

- `T`: The field's element type.

## Properties

### Length

```csharp
public int Length { get; }
```

Number of rows, matching the chunk's entity count.

### Elements

```csharp
public int Elements { get; }
```

Values per row: 1 for a scalar field, N for an array field.

### Stride

```csharp
public int Stride { get; }
```

Bytes between one row's value and the next. One whole component.

## Indexers

### this[]

```csharp
public ref T this[int row] { get; }
```

The field's value in one row, for a scalar field.

**Parameters**

- `row`

### this[]

```csharp
public ref T this[int row, int element] { get; }
```

One element of the field's value in one row.

**Parameters**

- `row`
- `element`

## Methods

### CopyRowTo

```csharp
public void CopyRowTo(int row, Span<T> destination)
```

Copies one row's values into `destination`.

**Parameters**

- `row`
- `destination`

For array fields, where the values within a row *are* contiguous even though rows are not - so a whole vector comes out in one copy rather than element by element.

### CopyRowFrom

```csharp
public void CopyRowFrom(int row, ReadOnlySpan<T> source)
```

Copies `source` into one row's values.

**Parameters**

- `row`
- `source`
