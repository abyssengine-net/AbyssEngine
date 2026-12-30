# ReadOnlyFieldView\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

One field of every row in a chunk, reached at the offset the engine reported, to read.

```csharp
public readonly ref struct ReadOnlyFieldView<T> where T : unmanaged
```

## Remarks

What [`Chunk.GetReadOnlyFieldView`](abyss.core.chunk.md#getreadonlyfieldviewt) gives for any column, read or written: as [`FieldView<T>`](abyss.core.fieldview-1.md), but its values are `ref readonly`, so the compiler refuses a write through it.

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
public ref readonly T this[int row] { get; }
```

The field's value in one row, for a scalar field.

**Parameters**

- `row`

### this[]

```csharp
public ref readonly T this[int row, int element] { get; }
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

Copies one row's values into `destination`, a whole array field in one copy.

**Parameters**

- `row`
- `destination`
