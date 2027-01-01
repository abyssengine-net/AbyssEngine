# ModelMaterial

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One material of a model, as Bevy's own surface says it, its textures by index.

```csharp
public record ModelMaterial
```

## Constructors

### ModelMaterial

```csharp
public ModelMaterial(string? Name, string Label, SceneMaterial Surface, int? BaseColorTexture, int? MetallicRoughnessTexture, int? NormalTexture, int? OcclusionTexture, int? EmissiveTexture)
```

One material of a model, as Bevy's own surface says it, its textures by index.

**Parameters**

- `Name`: What the file calls it.
- `Label`: `Materials/Stone`, as the import labels it by its name.
- `Surface`: Its numbers, its texture slots empty.
- `BaseColorTexture`: The texture its color is multiplied by.
- `MetallicRoughnessTexture`: The texture its roughness and metalness are multiplied by.
- `NormalTexture`: Its normal map.
- `OcclusionTexture`: The texture whose red darkens its ambient light.
- `EmissiveTexture`: The texture its light is multiplied by.

## Properties

### Name

```csharp
public string? Name { get; init; }
```

What the file calls it.

### Label

```csharp
public string Label { get; init; }
```

`Materials/Stone`, as the import labels it by its name.

### Surface

```csharp
public SceneMaterial Surface { get; init; }
```

Its numbers, its texture slots empty.

### BaseColorTexture

```csharp
public int? BaseColorTexture { get; init; }
```

The texture its color is multiplied by.

### MetallicRoughnessTexture

```csharp
public int? MetallicRoughnessTexture { get; init; }
```

The texture its roughness and metalness are multiplied by.

### NormalTexture

```csharp
public int? NormalTexture { get; init; }
```

Its normal map.

### OcclusionTexture

```csharp
public int? OcclusionTexture { get; init; }
```

The texture whose red darkens its ambient light.

### EmissiveTexture

```csharp
public int? EmissiveTexture { get; init; }
```

The texture its light is multiplied by.
