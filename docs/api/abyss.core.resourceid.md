# ResourceId

Record struct in `Abyss.Core`, from `Abyss.Core`.

An untyped resource id, as the native core knows it.

```csharp
public readonly record struct ResourceId
```

## Constructors

### ResourceId

```csharp
public ResourceId(uint Value)
```

An untyped resource id, as the native core knows it.

**Parameters**

- `Value`: The Bevy component id backing the resource.

## Properties

### Value

```csharp
public uint Value { get; init; }
```

The Bevy component id backing the resource.
