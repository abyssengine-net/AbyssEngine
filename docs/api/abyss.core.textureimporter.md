# TextureImporter

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's texture importer: an image file and its settings in, a KTX2 file out, with its mipmaps and no larger than its Max Size; and a preview of what it made.

```csharp
public static class TextureImporter
```

## Remarks

**No world, and any thread.** An import is a function of two files, so the editor runs as many at once as it has threads to spare, and tells the world of each as it lands ([`World.UseImported`](abyss.core.world.md#useimported)). A game built from the project never imports anything.

## Properties

### Extensions

```csharp
public static IReadOnlyList<string> Extensions { get; }
```

The extensions of an image the engine imports as a texture, as its texture importer decodes them: PNG, JPEG, BMP, TGA and WebP, which Bevy's own loader reads too, and a sky's HDR files, Radiance's `.hdr` and OpenEXR's `.exr`, which only an import reads; and a noise texture's settings, `.noise`, and a packed texture's channels, `.texture`, which only an import makes texels of.

### LightSuffixes

```csharp
public static IReadOnlyList<string> LightSuffixes { get; }
```

What a pack names the light a cubemap's sky gives after the cubemap's own path: its diffuse cube, then its specular one, as `abyss_core::texture::LIGHT_SUFFIXES` reads them.

### Version

```csharp
public static uint Version { get; }
```

The importer's version: a texture imported by any other is imported again.

## Methods

### IsImage

```csharp
public static bool IsImage(string path)
```

Whether `path` names an image the engine imports as a texture; see [`TextureImporter.Extensions`](abyss.core.textureimporter.md#extensions).

**Parameters**

- `path`

### LightMapsOf

```csharp
public static IReadOnlyList<string> LightMapsOf(string artifact)
```

Where a cubemap's import keeps the light its sky gives, beside `artifact`: `<id>.diffuse.ktx2`, then `<id>.specular.ktx2`, as the import writes them.

**Parameters**

- `artifact`

### Import

```csharp
public static ImportedTexture Import(string source, ImportSettings settings, string artifact)
```

Imports `source` as `settings` say, into `artifact`.

**Parameters**

- `source`: The image file, its whole path.
- `settings`: How it is imported.
- `artifact`: The KTX2 file to write, its whole path; written whole, its folder made.

**Returns** What it made.

**Exceptions**

- `AbyssException`: The source cannot be read or decoded, or the artifact written; the message says which and why.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### Import

```csharp
public static ImportedTexture Import(string source, ImportSettings settings, ImportTarget target, string artifact)
```

Imports `source` as `settings` say, for the GPUs `target` names, into `artifact`: a desktop's, as the editor draws with, or a phone's, in the ASTC its Compression or its Format picks.

**Parameters**

- `source`: The image file, its whole path.
- `settings`: How it is imported.
- `target`: What it is imported for.
- `artifact`: The KTX2 file to write, its whole path; written whole, its folder made.

**Returns** What it made.

**Exceptions**

- `AbyssException`: The source cannot be read or decoded, or the artifact written; the message says which and why.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### ImportPacked

```csharp
public static ImportedTexture ImportPacked(IReadOnlyList<PackedChannel> channels, string name, ImportSettings settings, ImportTarget target, string artifact)
```

Imports a packed texture, its red, green, blue and alpha each read from a channel of an image or set to a number as `channels` say, as `settings` say, for the GPUs `target` names, into `artifact`. Its size is the largest of its images', a smaller one stretched to it; of numbers alone, four texels square.

**Parameters**

- `channels`: Its four channels, red, green, blue and alpha, each image by its whole path.
- `name`: Its own file, its whole path, named in what an error says.
- `settings`: How it is imported.
- `target`: What it is imported for.
- `artifact`: The KTX2 file to write, its whole path; written whole, its folder made.

**Returns** What it made.

**Exceptions**

- `ArgumentException`: `channels` is not four channels.
- `AbyssException`: An image cannot be read or decoded, a value is outside 0 to 1, or the artifact cannot be written; the message says which and why.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### SourcePacked

```csharp
public static SourcePicture SourcePacked(IReadOnlyList<PackedChannel> channels, string name, uint largest)
```

The image a packed texture's `channels` make, as [`ImportPacked`](abyss.core.textureimporter.md#importpacked) imports it, given as [`TextureImporter.Source`](abyss.core.textureimporter.md#source) gives an image file: no wider or taller than `largest`, made smaller evenly where it is larger, with its own size.

**Parameters**

- `channels`: Its four channels, red, green, blue and alpha, each image by its whole path.
- `name`: Its own file, its whole path, named in what an error says.
- `largest`: The widest and tallest the picture is.

**Exceptions**

- `ArgumentException`: `channels` is not four channels.
- `AbyssException`: An image cannot be read or decoded, or a value is outside 0 to 1.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### Preview

```csharp
public static TexturePreview Preview(string artifact, uint level, uint slice, PreviewChannel channel, uint largest)
```

Mipmap `level` of an imported texture, as `channel`, no wider or taller than `largest`: of a 3D texture, its slice `slice`; of any other, slice 0 alone.

**Parameters**

- `artifact`
- `level`
- `slice`
- `channel`
- `largest`

**Exceptions**

- `AbyssException`: The file cannot be read or has no such level or slice.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### PreviewVolume

```csharp
public static TexturePreview PreviewVolume(string artifact, PreviewChannel channel, float yaw, float pitch, uint largest)
```

An imported 3D texture seen as a cube of smoke, `largest` pixels square: from `yaw` degrees round its up axis and `pitch` degrees above it, its `channel` how thick it is at each point, with the cube's edges.

**Parameters**

- `artifact`
- `channel`
- `yaw`
- `pitch`
- `largest`

**Exceptions**

- `AbyssException`: The file cannot be read or is no 3D texture.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).

### Source

```csharp
public static SourcePicture Source(string source, uint largest)
```

The image file `source` as it is - not its import - no wider or taller than `largest`, made smaller evenly where it is larger.

**Parameters**

- `source`
- `largest`

**Exceptions**

- `AbyssException`: The file cannot be read or decoded.
- `AbyssException`: In a game's executable, which is built without what only the editor does (`AbyssStatus.NotInBuiltGame`).
