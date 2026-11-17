# ListType\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

A list component registered with a [`World`](abyss.core.world.md): each entity carrying it holds a list of `T`, as many as it needs. See [`AbyssListAttribute`](abyss.core.abysslistattribute.md).

```csharp
public readonly struct ListType<T> where T : unmanaged
```

## Type parameters

- `T`: The plain-data struct one item is.

## Properties

### Id

```csharp
public ComponentId Id { get; }
```

The native component id.

## Methods

### Read

```csharp
public QueryTerm Read()
```

A query term that reads each entity's list.

### Write

```csharp
public QueryTerm Write()
```

A query term that reads and writes each entity's list: its items, and how many.

### With

```csharp
public QueryFilter With()
```

A filter requiring entities to carry the list, without selecting it.

### Without

```csharp
public QueryFilter Without()
```

A filter requiring entities not to carry the list.

## Operators

### implicit operator ComponentId

```csharp
public static implicit operator ComponentId(ListType<T> type)
```

Allows a list to be used wherever an untyped id is expected.

**Parameters**

- `type`
