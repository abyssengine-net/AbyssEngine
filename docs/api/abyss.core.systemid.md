# SystemId

Record struct in `Abyss.Core`, from `Abyss.Core`.

Identifies a system registered with a [`World`](abyss.core.world.md).

```csharp
public readonly record struct SystemId
```

## Remarks

Ids are assigned in registration order and are **not** stable across [`World.ClearSystems`](abyss.core.world.md#clearsystems), because hot reload replaces whole assemblies worth of systems at once and the registry is rebuilt rather than edited.

## Constructors

### SystemId

```csharp
public SystemId(uint Value)
```

Identifies a system registered with a [`World`](abyss.core.world.md).

**Parameters**

- `Value`: The native system id.

Ids are assigned in registration order and are **not** stable across [`World.ClearSystems`](abyss.core.world.md#clearsystems), because hot reload replaces whole assemblies worth of systems at once and the registry is rebuilt rather than edited.

## Properties

### Value

```csharp
public uint Value { get; init; }
```

The native system id.
