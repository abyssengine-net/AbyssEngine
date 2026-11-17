# Placed

Record struct in `Abyss.Core`, from `Abyss.Core`.

A transform to give an entity, as the editor's handles ask for one.

```csharp
public readonly record struct Placed
```

## Remarks

Laid out as `abyss_core::handle::Placed` is, 48 bytes.

## Constructors

### Placed

```csharp
public Placed(ulong Entity, Vector3 Translation, Quaternion Rotation, Vector3 Scale)
```

A transform to give an entity, as the editor's handles ask for one.

**Parameters**

- `Entity`: The entity, packed as the engine packs one.
- `Translation`: Where it is to be from its parent.
- `Rotation`: How it is to be turned.
- `Scale`: How it is to be scaled.

Laid out as `abyss_core::handle::Placed` is, 48 bytes.

## Properties

### Entity

```csharp
public ulong Entity { get; init; }
```

The entity, packed as the engine packs one.

### Translation

```csharp
public Vector3 Translation { get; init; }
```

Where it is to be from its parent.

### Rotation

```csharp
public Quaternion Rotation { get; init; }
```

How it is to be turned.

### Scale

```csharp
public Vector3 Scale { get; init; }
```

How it is to be scaled.
