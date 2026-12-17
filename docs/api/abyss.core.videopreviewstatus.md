# VideoPreviewStatus

Record struct in `Abyss.Core`, from `Abyss.Core`.

Where one of the editor's own videos is, and what its file holds.

```csharp
public readonly record struct VideoPreviewStatus
```

## Constructors

### VideoPreviewStatus

```csharp
public VideoPreviewStatus(VideoState State, double Time, double Length, int Width, int Height)
```

Where one of the editor's own videos is, and what its file holds.

**Parameters**

- `State`: Whether it plays: [`VideoState.Stopped`](abyss.core.videostate.md) where none plays in its texture, [`VideoState.Waiting`](abyss.core.videostate.md) until its first picture comes.
- `Time`: How far into it it is, in seconds.
- `Length`: How long it is, in seconds.
- `Width`: Its picture's width, in pixels.
- `Height`: Its picture's height, in pixels.

## Properties

### State

```csharp
public VideoState State { get; init; }
```

Whether it plays: [`VideoState.Stopped`](abyss.core.videostate.md) where none plays in its texture, [`VideoState.Waiting`](abyss.core.videostate.md) until its first picture comes.

### Time

```csharp
public double Time { get; init; }
```

How far into it it is, in seconds.

### Length

```csharp
public double Length { get; init; }
```

How long it is, in seconds.

### Width

```csharp
public int Width { get; init; }
```

Its picture's width, in pixels.

### Height

```csharp
public int Height { get; init; }
```

Its picture's height, in pixels.
