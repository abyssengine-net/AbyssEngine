# VideoAddress

Class in `Abyss.Core`, from `Abyss.Core`.

A video's key, which [`WorldVideos.Play`](abyss.core.worldvideos.md#play-1) plays on a Video Player. A video's own key, which the build writes, has its sound tracks on it: `Addresses.Cutscenes.Intro.Tracks.Music`.

```csharp
public class VideoAddress : AssetKey
```

## Constructors

### VideoAddress

```csharp
public VideoAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static VideoAddress FromId(AssetGuid id)
```

The key of the file of the identity `id`: one saved, made again.

**Parameters**

- `id`

**Exceptions**

- `ArgumentException`: The identity is none.
