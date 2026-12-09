# VideoTrackKey

Record struct in `Abyss.Core`, from `Abyss.Core`.

A sound track of a video, as the build writes a key of each from the video's sidecar: `Addresses.Cutscenes.Intro.Tracks.Music`, which [`WorldVideos`](abyss.core.worldvideos.md) mutes or sets by. A track taken out of the video is then a build error where its key is used, and a key used on a player showing another video is refused, rather than a number that sets another track.

```csharp
public readonly record struct VideoTrackKey
```

## Constructors

### VideoTrackKey

```csharp
public VideoTrackKey(string Name, int Index, string Video)
```

A sound track of a video, as the build writes a key of each from the video's sidecar: `Addresses.Cutscenes.Intro.Tracks.Music`, which [`WorldVideos`](abyss.core.worldvideos.md) mutes or sets by. A track taken out of the video is then a build error where its key is used, and a key used on a player showing another video is refused, rather than a number that sets another track.

**Parameters**

- `Name`: What the video calls it; empty for nothing.
- `Index`: Its place among the video's sound tracks, from 0, as the Inspector shows them.
- `Video`: The identity of the video it is a track of, thirty-two hexadecimal digits.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the video calls it; empty for nothing.

### Index

```csharp
public int Index { get; init; }
```

Its place among the video's sound tracks, from 0, as the Inspector shows them.

### Video

```csharp
public string Video { get; init; }
```

The identity of the video it is a track of, thirty-two hexadecimal digits.
