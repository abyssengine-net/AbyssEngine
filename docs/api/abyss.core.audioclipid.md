# AudioClipId

Record struct in `Abyss.Core`, from `Abyss.Core`.

The id of a sound clip the engine loaded. See [`MeshId`](abyss.core.meshid.md).

```csharp
public readonly record struct AudioClipId
```

## Remarks

A clip is a file of the project's - WAV, OGG Vorbis, MP3 or FLAC - or its entry in a pack, played by [`WorldAudio.Play`](abyss.core.worldaudio.md#play) and its kin, as often as asked and all at once if asked.

## Constructors

### AudioClipId

```csharp
public AudioClipId(ulong Value)
```

The id of a sound clip the engine loaded. See [`MeshId`](abyss.core.meshid.md).

**Parameters**

- `Value`: The engine's id.

A clip is a file of the project's - WAV, OGG Vorbis, MP3 or FLAC - or its entry in a pack, played by [`WorldAudio.Play`](abyss.core.worldaudio.md#play) and its kin, as often as asked and all at once if asked.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's id.

### None

```csharp
public static AudioClipId None { get; }
```

No clip.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no clip.

## Methods

### ToString

```csharp
public override string ToString()
```

The id as a person reads it: `sound clip 3`.
