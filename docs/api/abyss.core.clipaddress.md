# ClipAddress

Class in `Abyss.Core`, from `Abyss.Core`.

A clip's key, a model's or a clip file's, which [`AssetAccess.LoadClip`](abyss.core.assetaccess.md#loadclip) takes.

```csharp
public sealed class ClipAddress : AssetKey
```

## Constructors

### ClipAddress

```csharp
public ClipAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static ClipAddress FromId(AssetGuid id, string? clip = null)
```

The key of the clip of the identity `id`: a clip file's, or, with `clip`, a model's clip of that name, one saved, made again.

**Parameters**

- `id`
- `clip`

**Exceptions**

- `ArgumentException`: The identity is none.
