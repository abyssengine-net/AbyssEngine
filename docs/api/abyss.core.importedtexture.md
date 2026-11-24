# ImportedTexture

Record struct in `Abyss.Core`, from `Abyss.Core`.

What an import made: its size, its mipmaps, its format and what it takes on the GPU.

```csharp
public readonly record struct ImportedTexture
```

## Remarks

Laid out to match the engine's own `ImportedTexture`, forty bytes.

## Constructors

### ImportedTexture

```csharp
public ImportedTexture(uint Width, uint Height, uint Levels, ImportedFormat Format, ulong Bytes, uint SourceWidth, uint SourceHeight, uint Depth = 1)
```

What an import made: its size, its mipmaps, its format and what it takes on the GPU.

**Parameters**

- `Width`: Its width, after its Max Size.
- `Height`: Its height, after its Max Size.
- `Levels`: How many mipmaps it has, its own size counted: one with none.
- `Format`: What the GPU is given.
- `Bytes`: How many bytes all its mipmaps take on the GPU.
- `SourceWidth`: Its source's width.
- `SourceHeight`: Its source's height.
- `Depth`: How many slices deep it is: one for a flat texture or a cubemap.

Laid out to match the engine's own `ImportedTexture`, forty bytes.

## Properties

### Width

```csharp
public uint Width { get; init; }
```

Its width, after its Max Size.

### Height

```csharp
public uint Height { get; init; }
```

Its height, after its Max Size.

### Levels

```csharp
public uint Levels { get; init; }
```

How many mipmaps it has, its own size counted: one with none.

### Format

```csharp
public ImportedFormat Format { get; init; }
```

What the GPU is given.

### Bytes

```csharp
public ulong Bytes { get; init; }
```

How many bytes all its mipmaps take on the GPU.

### SourceWidth

```csharp
public uint SourceWidth { get; init; }
```

Its source's width.

### SourceHeight

```csharp
public uint SourceHeight { get; init; }
```

Its source's height.

### Depth

```csharp
public uint Depth { get; init; }
```

How many slices deep it is: one for a flat texture or a cubemap.

### FormatName

```csharp
public string FormatName { get; }
```

The format as the inspector names it: `RGBA8 sRGB`, `BC1 sRGB`, `BC5 linear`, `ASTC 6x6 sRGB`.
