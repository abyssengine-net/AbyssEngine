# ImageAddress

Class in `Abyss.Core`, from `Abyss.Core`.

An image's key, which [`AssetAccess.LoadImage`](abyss.core.assetaccess.md#loadimage) takes.

```csharp
public sealed class ImageAddress : AssetKey
```

## Constructors

### ImageAddress

```csharp
public ImageAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static ImageAddress FromId(AssetGuid id)
```

The key of the file of the identity `id`: one saved, made again.

**Parameters**

- `id`

**Exceptions**

- `ArgumentException`: The identity is none.
