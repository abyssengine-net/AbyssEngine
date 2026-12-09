# VideoTrack

Record struct in `Abyss.Core`, from `Abyss.Core`.

One of a video's sound tracks.

```csharp
public readonly record struct VideoTrack
```

## Constructors

### VideoTrack

```csharp
public VideoTrack(string Name, string Language, int Channels, int SampleRate, bool PlaysByDefault, float Volume, bool Muted)
```

One of a video's sound tracks.

**Parameters**

- `Name`: Its name, as the file has it; empty where it has none.
- `Language`: Its language, as the file has it: `und` where it says none.
- `Channels`: How many channels it has.
- `SampleRate`: Its samples a second.
- `PlaysByDefault`: Whether the file plays it by default; the others start muted.
- `Volume`: How loud it is, from 0, as [`WorldVideos.SetTrackVolume`](abyss.core.worldvideos.md#settrackvolume) set it: 1 otherwise.
- `Muted`: Whether it is muted, as [`WorldVideos.SetTrackMuted`](abyss.core.worldvideos.md#settrackmuted) set it, or as the file says otherwise.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name, as the file has it; empty where it has none.

### Language

```csharp
public string Language { get; init; }
```

Its language, as the file has it: `und` where it says none.

### Channels

```csharp
public int Channels { get; init; }
```

How many channels it has.

### SampleRate

```csharp
public int SampleRate { get; init; }
```

Its samples a second.

### PlaysByDefault

```csharp
public bool PlaysByDefault { get; init; }
```

Whether the file plays it by default; the others start muted.

### Volume

```csharp
public float Volume { get; init; }
```

How loud it is, from 0, as [`WorldVideos.SetTrackVolume`](abyss.core.worldvideos.md#settrackvolume) set it: 1 otherwise.

### Muted

```csharp
public bool Muted { get; init; }
```

Whether it is muted, as [`WorldVideos.SetTrackMuted`](abyss.core.worldvideos.md#settrackmuted) set it, or as the file says otherwise.
