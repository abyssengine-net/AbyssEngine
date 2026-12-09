# VideoTrackName

Record in `Abyss.Core`, from `Abyss.Core`.

One of a video's sound tracks, as the video's sidecar keeps it for the key the build writes of it: `Addresses.Cutscenes.Intro.Tracks.Music`.

```csharp
public record VideoTrackName
```

## Constructors

### VideoTrackName

```csharp
public VideoTrackName(string Name, string Language, bool ByDefault)
```

One of a video's sound tracks, as the video's sidecar keeps it for the key the build writes of it: `Addresses.Cutscenes.Intro.Tracks.Music`.

**Parameters**

- `Name`: What the video calls it; empty for nothing.
- `Language`: Its language as the video says it, `eng`; `und` or empty for none.
- `ByDefault`: Whether it plays by default; the others start muted.

## Properties

### Name

```csharp
public string Name { get; init; }
```

What the video calls it; empty for nothing.

### Language

```csharp
public string Language { get; init; }
```

Its language as the video says it, `eng`; `und` or empty for none.

### ByDefault

```csharp
public bool ByDefault { get; init; }
```

Whether it plays by default; the others start muted.

## Methods

### Of

```csharp
public static IReadOnlyList<VideoTrackName> Of(VideoDescription described)
```

Every sound track of a video, in its order, as [`VideoFiles.Describe`](abyss.core.videofiles.md#describe) reads them.

**Parameters**

- `described`
