# AudioAddress

Class in `Abyss.Core`, from `Abyss.Core`.

A sound's key, which [`AssetAccess.LoadAudioClip`](abyss.core.assetaccess.md#loadaudioclip) takes.

```csharp
public sealed class AudioAddress : AssetKey
```

## Constructors

### AudioAddress

```csharp
public AudioAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static AudioAddress FromId(AssetGuid id)
```

The key of the file of the identity `id`: one saved, made again.

**Parameters**

- `id`

**Exceptions**

- `ArgumentException`: The identity is none.
