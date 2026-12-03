# RenderTextureFile

Record in `Abyss.Core`, from `Abyss.Core`.

A render texture's file, `.rtex`: a picture a camera draws into each frame, which a material, a UI image or a sprite shows as any image - a monitor in the level, a minimap, a portrait. The file says only how big the picture is and how it is drawn; its pixels are never kept. A camera's Target Texture names it, and so does a material's texture slot, by the file's identity.

```csharp
public record RenderTextureFile
```

## Remarks

A camera draws into its picture while the editor edits as well as while the game plays. One sized by the screen follows the window, or the Game view in the editor. Code makes one with no file by [`World.CreateRenderTexture`](abyss.core.world.md#createrendertexture) and points a camera at it by [`WorldCameras.SetTexture`](abyss.core.worldcameras.md#settexture). See `abyss_core::render_texture`.

## Properties

### Size

```csharp
public RenderTextureSize Size { get; init; }
```

How it is sized.

### Width

```csharp
public int Width { get; init; }
```

How many pixels across, where it is [`RenderTextureSize.Fixed`](abyss.core.rendertexturesize.md): 1 to [`RenderTextureFile.Largest`](abyss.core.rendertexturefile.md#largest).

### Height

```csharp
public int Height { get; init; }
```

How many pixels down, where it is [`RenderTextureSize.Fixed`](abyss.core.rendertexturesize.md): 1 to [`RenderTextureFile.Largest`](abyss.core.rendertexturefile.md#largest).

### Scale

```csharp
public float Scale { get; init; }
```

What share of the screen's size it is, where it is [`RenderTextureSize.Screen`](abyss.core.rendertexturesize.md): 1 the whole of it, 0.5 half across and half down.

### Hdr

```csharp
public bool Hdr { get; init; }
```

Whether it holds colors brighter than white, 16 bits a channel, for a material that glows by them; 8 bits a channel in sRGB otherwise.

### Mipmaps

```csharp
public bool Mipmaps { get; init; }
```

Whether it has mipmaps, made again from each picture its cameras draw, so it is smooth rather than grainy where it is shown small or far away; 16 bits a channel then.

### Filter

```csharp
public RenderTextureFilter Filter { get; init; }
```

How it is sampled.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether a path names a render texture's file, by its extension.

**Parameters**

- `path`

### Parse

```csharp
public static RenderTextureFile Parse(string text)
```

Reads a render texture's file; what it leaves out is as a new one has it.

**Parameters**

- `text`

**Exceptions**

- `FormatException`: The text is not a render texture's.

### ToJson

```csharp
public string ToJson()
```

The file's text: what [`RenderTextureFile.Parse`](abyss.core.rendertexturefile.md#parse) reads back, every field written, lines ending in `\n`.

### SizeOn

```csharp
public (int Width, int Height) SizeOn(int screenWidth, int screenHeight)
```

How big its picture is on a screen `screenWidth` by `screenHeight` pixels, as the engine makes it: a pixel at least each way, and no more than [`RenderTextureFile.Largest`](abyss.core.rendertexturefile.md#largest).

**Parameters**

- `screenWidth`
- `screenHeight`

### Described

```csharp
public string Described()
```

How big it is, as the Project panel and the Inspector say it: `512 x 512`, `Screen x 0.5`, with HDR after where it is.

## Constants

### Extension

```csharp
public const string Extension = ".rtex"
```

The extension a render texture's file has.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The format of the file this writes.

### Largest

```csharp
public const int Largest = 8192
```

The longest side a render texture is made with, in pixels.
