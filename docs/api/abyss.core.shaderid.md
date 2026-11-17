# ShaderId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of a shader read out of a game's `shaders` folder. See [`MeshId`](abyss.core.meshid.md).

```csharp
public readonly record struct ShaderId
```

## Constructors

### ShaderId

```csharp
public ShaderId(ulong Value)
```

The id of a shader read out of a game's `shaders` folder. See [`MeshId`](abyss.core.meshid.md).

**Parameters**

- `Value`: The engine's id.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `shader 3`.
