# VideoDescription

Record in `Abyss.Core`, from `Abyss.Core`.

What a video file holds, as [`VideoFiles.Describe`](abyss.core.videofiles.md#describe) reads it.

```csharp
public record VideoDescription
```

## Constructors

### VideoDescription

```csharp
public VideoDescription(double Length, int Width, int Height, IReadOnlyList<VideoTrack> Tracks)
```

What a video file holds, as [`VideoFiles.Describe`](abyss.core.videofiles.md#describe) reads it.

**Parameters**

- `Length`: How long it is, in seconds.
- `Width`: Its picture's width, in pixels; 0 for a video of sound alone.
- `Height`: Its picture's height, in pixels; 0 for a video of sound alone.
- `Tracks`: Its sound tracks, in the file's order: what a Video Player's tracks are numbered by.

## Properties

### Length

```csharp
public double Length { get; init; }
```

How long it is, in seconds.

### Width

```csharp
public int Width { get; init; }
```

Its picture's width, in pixels; 0 for a video of sound alone.

### Height

```csharp
public int Height { get; init; }
```

Its picture's height, in pixels; 0 for a video of sound alone.

### Tracks

```csharp
public IReadOnlyList<VideoTrack> Tracks { get; init; }
```

Its sound tracks, in the file's order: what a Video Player's tracks are numbered by.
