# AnimationClipFiles

Class in `Abyss.Core`, from `Abyss.Core`.

A clip as a file of its own: an `.anim` in a game's assets holding one clip, with a sprite's frames and the events, curves and sync markers a model's clip has.

```csharp
public static class AnimationClipFiles
```

## Remarks

It plays like a model's clip: loaded by path with [`World.LoadClip`](abyss.core.world.md#loadclip), played on an animator, named by a controller's state. During play its frames are written into the animator's own sprite (the image and its slice), each shown until the next, the last for one sample. It is JSON:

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
  "markers": [ { "time": 0, "name": "LeftDown" } ],
  "root": {
    "keys": [
      { "time": 0, "move": [0, 0, 0], "turn": 0 },
      { "time": 0.5, "move": [0, 0, 0.7], "turn": 0 }
    ]
  }
}
```

A frame names its image by path and, under `guid`, by identity, so a moved or renamed image is still found; for an image cut into slices, it names the slice by identity.

A curve key has a `time` and a `value`, and optionally how it continues to the next key (`ease`: `smooth`, `linear` or `constant`) and its `in` and `out` slopes, in value per second; an omitted slope is the one between the neighboring keys ([`ClipCurve.AutoSlope`](abyss.core.clipcurve.md#autoslope)).

A rotation is keyed either as angles (curves of `Transform.rotation.x`, `.y` and `.z` in degrees, as in the Inspector, which spin as far as their values say) or as orientations, each key a whole quaternion ([`ClipOrientation`](abyss.core.cliporientation.md)). The engine plays either as a rotation.

A model's clip copied into a clip file brings the root motion its import took out of the root bone ([`ClipRootMotion`](abyss.core.cliprootmotion.md)), which moves an animator applying root motion as the model's clip does.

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
