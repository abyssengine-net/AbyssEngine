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
