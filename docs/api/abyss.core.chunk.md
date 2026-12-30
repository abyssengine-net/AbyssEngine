# Chunk

Struct in `Abyss.Core`, from `Abyss.Core`.

One contiguous block of entities, exposing each queried component as a span over Bevy's own storage.

```csharp
public readonly ref struct Chunk
```

## Remarks

Spans obtained here point into native memory. Writing to one writes to the world; no copy is made in either direction.

## Properties

### Count

```csharp
public int Count { get; }
```

Number of entities in this chunk.

### Entities

```csharp
public ReadOnlySpan<ulong> Entities { get; }
```

The entity ids of this chunk's rows, in the same order as every component column.

Each value is a Bevy `Entity` in its packed 64-bit form: index in the low 32 bits, generation in the high 32.

## Methods

### GetSpan\<T\>

```csharp
public Span<T> GetSpan<T>(int column) where T : unmanaged
```

Gets a writable span over one component column.

**Type parameters**

- `T`: The component struct. Must be the same size as the registered component; a mismatch is rejected rather than reinterpreted, because reinterpreting native storage as the wrong type is unrecoverable.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

**Exceptions**

- `InvalidOperationException`: The column was declared read-only, holds a component whose values are not plain data - Bevy's or a plugin's, which [`Chunk.GetFieldView`](abyss.core.chunk.md#getfieldviewt) writes a field at a time - or the chunk's pointers have gone stale.

### GetLists\<T\>

```csharp
public ListColumn<T> GetLists<T>(int column) where T : unmanaged
```

Gets the lists of one column, one for each row: a list component's, each to read and write in place. See [`DynamicList<T>`](abyss.core.dynamiclist-1.md).

**Type parameters**

- `T`: The plain-data struct one item is; must be the size the list says.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

**Exceptions**

- `InvalidOperationException`: The column was declared read-only, holds no lists, or the chunk's pointers have gone stale.

### GetReadOnlyLists\<T\>

```csharp
public ReadOnlyListColumn<T> GetReadOnlyLists<T>(int column) where T : unmanaged
```

Gets the lists of one column, one for each row, to read.

**Type parameters**

- `T`: The plain-data struct one item is; must be the size the list says.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

**Exceptions**

- `InvalidOperationException`: The column holds no lists, or the chunk's pointers have gone stale.

### GetChildren

```csharp
public ChildrenColumn GetChildren(int column)
```

Gets the children of each row of one column, Bevy's `Children`, to read.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

**Exceptions**

- `InvalidOperationException`: The column holds no `Children`, its term not [`World.Children`](abyss.core.world.md#children)'s, or the chunk's pointers have gone stale.

### GetNames

```csharp
public NameColumn GetNames(int column)
```

Gets the name of each row of one column, Bevy's `Name`, to read.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

**Exceptions**

- `InvalidOperationException`: The column holds no `Name`, its term not [`World.Name`](abyss.core.world.md#name)'s, or the chunk's pointers have gone stale.

### GetReadOnlySpan\<T\>

```csharp
public ReadOnlySpan<T> GetReadOnlySpan<T>(int column) where T : unmanaged
```

Gets a read-only span over one component column.

**Type parameters**

- `T`: The component struct; must match the registered element size.

**Parameters**

- `column`: Index of the column, matching the order the query's terms were given.

### GetFieldView\<T\>

```csharp
public FieldView<T> GetFieldView<T>(int column, ComponentField field) where T : unmanaged
```

Gets a view over one *field* of a written column, at the offset the engine reported, to read and write.

**Type parameters**

- `T`: Must match the field's [`ComponentField.Kind`](abyss.core.componentfield.md#kind).

**Parameters**

- `column`: Index of the column the field belongs to.
- `field`: The field, from the component's layout.

**Exceptions**

- `InvalidOperationException`: The column was declared read-only, the field names an entity ([`FieldKind.Entity`](abyss.core.fieldkind.md)), which a system reads and never writes, `T` is not what the field holds, the field is another component's, or the chunk's pointers have gone stale.

For components C\# cannot mirror safely: anything Bevy or a plugin declares, `#[repr(Rust)]`, the offset from [`ComponentLayout`](abyss.core.componentlayout.md). Prefer [`Chunk.GetSpan`](abyss.core.chunk.md#getspant) where the layout is known: this strides a whole component per value. A column only read is viewed with [`Chunk.GetReadOnlyFieldView`](abyss.core.chunk.md#getreadonlyfieldviewt).

### GetReadOnlyFieldView\<T\>

```csharp
public ReadOnlyFieldView<T> GetReadOnlyFieldView<T>(int column, ComponentField field) where T : unmanaged
```

Gets a view over one *field* of a column, read or written, at the offset the engine reported, to read.

**Type parameters**

- `T`: Must match the field's [`ComponentField.Kind`](abyss.core.componentfield.md#kind).

**Parameters**

- `column`: Index of the column the field belongs to.
- `field`: The field, from the component's layout.

**Exceptions**

- `InvalidOperationException`: `T` is not what the field holds, the field is another component's, or the chunk's pointers have gone stale.
