# ComponentLayout

Class in `Abyss.Core`, from `Abyss.Core`.

Where every field of a component actually sits.

```csharp
public sealed class ComponentLayout
```

## Remarks

Bevy's and its plugins' components are `#[repr(Rust)]`: the compiler may reorder fields and pad them, so a C\# look-alike struct would silently misread after a Bevy, Rust or optimization change. The engine reports every offset from the compiler, and C\# reads there, straight into Bevy's storage.

**Not free:** one field is a strided walk, a whole component between values. For a `#[repr(C)]` component, a C\# mirror with [`Chunk.GetSpan`](abyss.core.chunk.md#getspant) is faster.

## Properties

### Component

```csharp
public string Component { get; }
```

The name the component is bound by.

### Id

```csharp
public ComponentId Id { get; }
```

The component's id, so a query can select it without a mirror type.

### Size

```csharp
public int Size { get; }
```

Size of one value, which is also the stride between rows in a column.

### Fields

```csharp
public IReadOnlyList<ComponentField> Fields { get; }
```

The fields, in the order the engine reported them.

## Indexers

### this[]

```csharp
public ComponentField this[string name] { get; }
```

Finds a field by name.

**Parameters**

- `name`

**Exceptions**

- `ArgumentException`: No field of that name is described.

## Methods

### Read

```csharp
public QueryTerm Read()
```

A term selecting this component for reading.

### Write

```csharp
public QueryTerm Write()
```

A term selecting this component for writing.

**Exceptions**

- `InvalidOperationException`: It holds an entity, which is read, never written: a parent is changed through commands, which keep the hierarchy whole ([`FieldKind.Entity`](abyss.core.fieldkind.md)).

### Has

```csharp
public bool Has(string name)
```

Whether a field of that name is described.

**Parameters**

- `name`
