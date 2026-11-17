# SceneAsset

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Something the scene's entities refer to, under a key local to the file: an image, by its path; a material, by its path where it came from a model, else by its numbers; a mesh, by its path where loaded, else by a name its game supplies (one nobody supplies is reported).

```csharp
public sealed class SceneAsset
```

## Properties

### Name

```csharp
public required string Name { get; init; }
```

The key entities refer to this by, unique within the document.

### Kind

```csharp
public required SceneAssetKind Kind { get; init; }
```

Which of the three kinds this is.

### Path

```csharp
public string? Path { get; init; }
```

Where the file is, relative to the asset root, or `null` for something a program built or described, which only its own game can open: always set for an image.

### Guid

```csharp
public AssetGuid Guid { get; init; }
```

What the file is called, as opposed to where it is.

The file's own identity, from its sidecar, so a scene survives the file being moved or renamed. Both it and [`SceneAsset.Path`](abyss.core.scenes.sceneasset.md#path) are written, and the identity wins; the path answers where no database is behind it or the sidecar is lost. A container's label, `#Mesh0/Primitive0`, is the path's.

### Material

```csharp
public SceneMaterial? Material { get; init; }
```

What the surface looks like, for a [`SceneAssetKind.Material`](abyss.core.scenes.sceneassetkind.md) somebody described. `null` for one that came from a file, which carries a [`SceneAsset.Path`](abyss.core.scenes.sceneasset.md#path) instead.
