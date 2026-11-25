# AnimationClipFiles

Class in `Abyss.Core`, from `Abyss.Core`.

A clip as a file of its own: an `.anim` in a game's assets, which holds one clip — a sprite's frames, and the events, curves and sync markers a model's clip has.

```csharp
public static class AnimationClipFiles
```

## Remarks

**Played as a model's clip is**: loaded by its path with [`World.LoadClip`](abyss.core.world.md#loadclip), played on an animator, named by a controller's state. Its frames are written into the animator's own sprite as it plays — the image, and the slice of it — each shown until the next, the last for one sample. It is JSON:

```csharp
{
  "abyssClip": 1,
  "samples": 12,
  "loop": true,
  "frames": [
    { "time": 0, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "e1f027e90c274848" },
    { "time": 0.083333336, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "11ee6444f37c5ed7" }
  ],
  "events": [ { "time": 0.5, "type": "Footstep", "fields": {} } ],
  "curves": [
    {
      "field": "Footing.Plant",
      "smooth": true,
      "keys": [
        { "time": 0, "value": 0, "out": 0 },
        { "time": 0.5, "value": 1, "ease": "constant" }
      ]
    }
  ],
  "orientations": [
    {
      "path": "Head",
      "keys": [
        { "time": 0, "rotation": [0, 0, 0, 1] },
        { "time": 0.5, "rotation": [0, 0.7071068, 0, 0.7071068], "ease": "constant" }
      ]
    }
  ],
  "markers": [ { "time": 0, "name": "LeftDown" } ]
}
```

A frame names its image by its path and, under `guid`, by its identity, so an image moved or renamed is still found; and of an image cut into slices, the slice by its identity.

A curve's key is its `time` and `value`, and where it says them, how it goes on to the next (`ease`: `smooth`, `linear` or `constant`) and the slopes it comes `in` and goes `out` at, in its value a second; a slope it does not say is the one between the keys either side ([`ClipCurve.AutoSlope`](abyss.core.clipcurve.md#autoslope)).

A turn is keyed as angles — curves of `Transform.rotation.x`, `.y` and `.z` in degrees, the inspector's, which spin as far as their numbers say — or as orientations, each key a whole rotation ([`ClipOrientation`](abyss.core.cliporientation.md)). The engine plays either as a rotation.

## Properties

### New

```csharp
public static string New { get; }
```

What a new clip file says: nothing on it yet, twelve samples a second, looping.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether a path names a clip file, by its extension, and not one of a model's clips.

**Parameters**

- `path`

### NameOf

```csharp
public static string? NameOf(string path)
```

What a clip is called: a model's by its name after the `#`, a clip file by its file's name; null for a path that is neither.

**Parameters**

- `path`

## Constants

### Extension

```csharp
public const string Extension = ".anim"
```

The extension a clip file has.

### Version

```csharp
public const int Version = 1
```

The version of a clip file this build writes, and the one it reads.

### Key

```csharp
public const string Key = "abyssClip"
```

The key that says a file is a clip file, and which version.

### Samples

```csharp
public const float Samples = 12
```

How many samples a second a clip has where nothing says otherwise: twelve, as slices dragged together are played.

### MostSamples

```csharp
public const float MostSamples = 1000
```

The most samples a second a clip may have.
