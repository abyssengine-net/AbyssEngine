# ClipFrame

Record struct in `Abyss.Core`, from `Abyss.Core`.

One frame of a clip file: the image a sprite shows from a time on, and the slice of it.

```csharp
public readonly record struct ClipFrame
```

## Constructors

### ClipFrame

```csharp
public ClipFrame(float Time, string Image, AssetGuid Guid, ulong? Slice)
```

One frame of a clip file: the image a sprite shows from a time on, and the slice of it.

**Parameters**

- `Time`: When it is shown from, in seconds from the clip's start.
- `Image`: The image, by its path under the asset root.
- `Guid`: The image's identity, which finds it where it has moved; [`AssetGuid.None`](abyss.core.assetguid.md#none) where it is not known.
- `Slice`: The slice of it, by its identity; null for the whole image.

## Properties

### Time

```csharp
public float Time { get; init; }
```

When it is shown from, in seconds from the clip's start.

### Image

```csharp
public string Image { get; init; }
```

The image, by its path under the asset root.

### Guid

```csharp
public AssetGuid Guid { get; init; }
```

The image's identity, which finds it where it has moved; [`AssetGuid.None`](abyss.core.assetguid.md#none) where it is not known.

### Slice

```csharp
public ulong? Slice { get; init; }
```

The slice of it, by its identity; null for the whole image.
