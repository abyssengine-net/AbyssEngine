# ComponentType\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

A component type registered with a [`World`](abyss.core.world.md), carrying the CLR type it maps to.

```csharp
public readonly struct ComponentType<T> where T : unmanaged
```

## Remarks

The type parameter is what lets [`Chunk.GetSpan`](abyss.core.chunk.md#getspant) hand back a typed span without the caller restating the element type, and what lets the query validate that a column really does hold `T`-sized elements.

## Type parameters

- `T`: The plain-data struct this component stores.

## Properties

### Id

```csharp
public ComponentId Id { get; }
```

The native component id.

### Size

```csharp
public static int Size { get; }
```

Size of one element in bytes.

## Methods

### Read

```csharp
public QueryTerm Read()
```

A query term that reads this component.

### Write

```csharp
public QueryTerm Write()
```

A query term that reads and writes this component.

### With

```csharp
public QueryFilter With()
```

A filter requiring entities to have this component, without selecting it.

### Without

```csharp
public QueryFilter Without()
```

A filter requiring entities not to have this component.

## Operators

### implicit operator ComponentId

```csharp
public static implicit operator ComponentId(ComponentType<T> type)
```

Allows a typed component to be used wherever an untyped id is expected.

**Parameters**

- `type`
