# ResourceType\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

A resource type registered with a [`World`](abyss.core.world.md) — singleton data with no entity attached.

```csharp
public readonly struct ResourceType<T> where T : unmanaged
```

## Remarks

Registration and insertion are separate, mirroring components: a system can declare access to a resource before anything has supplied a value, just as it can query a component no entity has yet.

## Type parameters

- `T`: The plain-data struct this resource stores.

## Properties

### Id

```csharp
public ResourceId Id { get; }
```

The native resource id.

## Methods

### Read

```csharp
public ResourceTerm Read()
```

A term declaring read access to this resource.

### Write

```csharp
public ResourceTerm Write()
```

A term declaring read/write access to this resource.

## Operators

### implicit operator ResourceId

```csharp
public static implicit operator ResourceId(ResourceType<T> type)
```

Allows a typed resource to be used wherever an untyped id is expected.

**Parameters**

- `type`
