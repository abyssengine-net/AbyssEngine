# SettingsImage

Record in `Abyss.Core`, from `Abyss.Core`.

An image a setting names: by its path under the assets and by its identity, which finds it where it has been moved.

```csharp
public record SettingsImage
```

## Constructors

### SettingsImage

```csharp
public SettingsImage(string Path, AssetGuid Guid)
```

An image a setting names: by its path under the assets and by its identity, which finds it where it has been moved.

**Parameters**

- `Path`: The image, `textures/icon.png`.
- `Guid`: Its identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.

## Properties

### Path

```csharp
public string Path { get; init; }
```

The image, `textures/icon.png`.

### Guid

```csharp
public AssetGuid Guid { get; init; }
```

Its identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.
