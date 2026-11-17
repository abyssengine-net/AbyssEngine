# MaterialId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of a material the engine created. See [`MeshId`](abyss.core.meshid.md).

```csharp
public readonly record struct MaterialId
```

## Constructors

### MaterialId

```csharp
public MaterialId(ulong Value)
```

The id of a material the engine created. See [`MeshId`](abyss.core.meshid.md).

**Parameters**

- `Value`: The engine's id.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id.

### RunsShader

```csharp
public bool RunsShader { get; }
```

Whether it runs a game's shader, rather than Bevy's own surface: the only kind a UI element is drawn with.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `material 3`.
