# VideoFiles

Class in `Abyss.Core`, from `Abyss.Core`.

Video files: an MP4, which a Video Player plays into a render texture.

```csharp
public static class VideoFiles
```

## Remarks

A video is played from its own file by the platform's own decoder, never read into memory, so it can be as long as it needs. H.264 pictures with AAC sound play everywhere. See `abyss_core::video`.

## Properties

### Extensions

```csharp
public static IReadOnlyList<string> Extensions { get; }
```

The extensions a video file has.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether the file at `path` is a video, by its extension.

**Parameters**

- `path`: A file's path or name.

### Describe

```csharp
public static VideoDescription Describe(string path)
```

What the video file at `path` holds, read by the engine from its header: its length, its picture's size and its sound tracks, each with whether it plays by default. Nothing is decoded.

**Parameters**

- `path`: The file's whole path.

**Exceptions**

- `AbyssException`: The file cannot be opened, or holds no MP4.
