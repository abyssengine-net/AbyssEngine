# BakedBy

Record in `Abyss.Core`, from `Abyss.Core`.

What one baker made of a model.

```csharp
public record BakedBy
```

## Constructors

### BakedBy

```csharp
public BakedBy(string Baker, string Version, int Meshes, string? Problem)
```

What one baker made of a model.

**Parameters**

- `Baker`: The baker's name.
- `Version`: The version it baked as.
- `Meshes`: How many of the model's meshes it baked.
- `Problem`: What went wrong, or null.

## Properties

### Baker

```csharp
public string Baker { get; init; }
```

The baker's name.

### Version

```csharp
public string Version { get; init; }
```

The version it baked as.

### Meshes

```csharp
public int Meshes { get; init; }
```

How many of the model's meshes it baked.

### Problem

```csharp
public string? Problem { get; init; }
```

What went wrong, or null.
