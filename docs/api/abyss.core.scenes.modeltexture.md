# ModelTexture

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

One texture of a model.

```csharp
public record ModelTexture
```

## Constructors

### ModelTexture

```csharp
public ModelTexture(string Label, string? File, ImportSettings Settings, string? Problem)
```

One texture of a model.

**Parameters**

- `Label`: `Textures/Bark`, as the import labels it by its name.
- `File`: Where its image is, relative to the model, when that is a file of its own; null when the model carries it and it was imported beside the model's meshes.
- `Settings`: How the import read and samples one the model carries: as numbers or color, a normal map or not, its filter and wrap.
- `Problem`: Why one the model carries could not be imported, or null.

## Properties

### Label

```csharp
public string Label { get; init; }
```

`Textures/Bark`, as the import labels it by its name.

### File

```csharp
public string? File { get; init; }
```

Where its image is, relative to the model, when that is a file of its own; null when the model carries it and it was imported beside the model's meshes.

### Settings

```csharp
public ImportSettings Settings { get; init; }
```

How the import read and samples one the model carries: as numbers or color, a normal map or not, its filter and wrap.

### Problem

```csharp
public string? Problem { get; init; }
```

Why one the model carries could not be imported, or null.

### PackedFrom

```csharp
public IReadOnlyList<int> PackedFrom { get; init; }
```

The textures, by their place in [`ModelDescription.Textures`](abyss.core.scenes.modeldescription.md#textures), whose roughness and metalness maps the import packed into this one, which the model then carries: none for a texture of the file.
