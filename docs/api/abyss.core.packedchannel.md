# PackedChannel

Record struct in `Abyss.Core`, from `Abyss.Core`.

One channel of a packed texture as its import reads it: a channel of an image, as it is stored, or a number; see [`ImportPacked`](abyss.core.textureimporter.md#importpacked).

```csharp
public readonly record struct PackedChannel
```

## Constructors

### PackedChannel

```csharp
public PackedChannel(string? File, PackedChannelSource From, bool Invert, float Value)
```

One channel of a packed texture as its import reads it: a channel of an image, as it is stored, or a number; see [`ImportPacked`](abyss.core.textureimporter.md#importpacked).

**Parameters**

- `File`: The image it reads, its whole path; null where it holds `Value`.
- `From`: Which of the image's channels it reads.
- `Invert`: Whether what it reads is turned over, one less it: a smoothness map read as roughness.
- `Value`: What it holds where it reads no image, from 0 to 1.

## Properties

### File

```csharp
public string? File { get; init; }
```

The image it reads, its whole path; null where it holds `Value`.

### From

```csharp
public PackedChannelSource From { get; init; }
```

Which of the image's channels it reads.

### Invert

```csharp
public bool Invert { get; init; }
```

Whether what it reads is turned over, one less it: a smoothness map read as roughness.

### Value

```csharp
public float Value { get; init; }
```

What it holds where it reads no image, from 0 to 1.
