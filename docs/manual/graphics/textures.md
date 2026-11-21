# Textures

A texture is an image the GPU draws with, on a material, as a sprite or in a UI. This page covers import settings, compression on each platform, cubemaps for skies, and images your code makes.

## Image files

Put images anywhere in your project's `assets/` folder. The editor reads these:

| Format | Extensions |
| --- | --- |
| PNG | `.png` |
| JPEG | `.jpg`, `.jpeg` |
| BMP | `.bmp` |
| TGA | `.tga` |
| WebP | `.webp`, lossy or lossless. An animated WebP imports its first frame. |
| Radiance HDR | `.hdr` |
| OpenEXR | `.exr` |

To draw with an image, drag it onto a material's texture slot (see [Meshes and materials](meshes-and-materials.md)), or set its **Texture Type** to **Sprite (2D and UI)** to draw it in 2D.

## Import settings

The editor imports each image into the `cache/` folder, scaled to its **Max Size**, with mipmaps, and compressed. Your source file doesn't change. An image is imported again when its file or settings change. See [Importing](../concepts/assets.md#importing).

To change how an image imports:

1. Select it in the Project panel. The Inspector shows its import settings.
2. Change the settings.
3. Click **Apply** to import it again, or **Revert** to undo your changes.

By default, an image imports with mipmaps, a Max Size of 2048, bilinear filtering, repeating edges and Normal Quality compression.

### Texture

**Texture Type** says what the image is for. Each type sets its own defaults. A sprite has no mipmaps and clamps at its edges. The other types have mipmaps and repeat.

| Texture Type | Use it for |
| --- | --- |
| **Default** | A picture, such as a base color or an emissive map. |
| **Normal Map** | A normal map. |
| **Sprite (2D and UI)** | An image drawn at its own size in 2D or in a UI. |
| **Single Channel** | A mask, height map or roughness map. Only the red channel is kept. |
| **Cubemap** | A sky. See [Cubemaps](#cubemaps). |

A sprite adds **Sprite Mode** (**Single** or **Multiple**) and **Pixels Per Unit**. With Multiple, **Sprite Editor** opens the image to cut into slices. See [Sprites](../2d/sprites.md).

Turn **sRGB (Color Texture)** off for an image that holds data, such as a metallic-roughness map or a mask. It's grayed for Normal Map and Single Channel.

### Mipmaps

Mipmaps are smaller copies of a texture, down to one texel, so distant surfaces don't shimmer. They take a third more memory.

| Property | Description |
| --- | --- |
| **Generate Mipmaps** | Makes the smaller copies. Turn it off for an image drawn at its own size. |
| **Mipmap Filtering** | **Box** is soft and suits most textures. **Kaiser** is sharper, with a little ringing. |

### Sampling

| Property | Description |
| --- | --- |
| **Filter Mode** | **Point (no filter)** for pixel art, **Bilinear** to blend texels, or **Trilinear** to blend mipmaps too. |
| **Aniso Level** | 1 to 16. Higher keeps surfaces seen at a slant sharp. Grayed for Point. |
| **Wrap Mode** | Past the edges, **Repeat** tiles, **Clamp** stretches the edge, and **Mirror** tiles flipped. |

Changes to Filter Mode and Aniso Level apply without importing again.

### Size and Compression

| Property | Description |
| --- | --- |
| **Max Size** | The longest side, from 32 to 8192. A larger image is scaled down, keeping its shape. |
| **Compression** | **None**, **Low Quality**, **Normal Quality** or **High Quality**. See [Compression](#compression). |
| **Format** | What the last import produced, such as `BC1 sRGB · 2048 × 2048 · 2.7 MB`. |

The section has a tab for each platform. See [Settings for each platform](#settings-for-each-platform).

### Preview

The preview shows the imported texture. Use **RGB**, **R**, **G**, **B** or **A** to see the color or one channel, and the slider to pick a mipmap.

## Compression

A compressed texture takes a quarter or an eighth of the memory, with a little less detail. The format depends on the type, the Compression setting and whether the image has transparency:

| Texture | None | Low or Normal Quality | High Quality |
| --- | --- | --- | --- |
| Default or Sprite, opaque | RGBA8, 4 bytes a texel | BC1, half a byte | BC7, 1 byte |
| Default or Sprite, transparent | RGBA8, 4 bytes | BC3, 1 byte | BC7, 1 byte |
| Normal Map | RGBA8, 4 bytes | BC5, 1 byte | BC5, 1 byte |
| Single Channel | R8, 1 byte | BC4, half a byte | BC4, half a byte |

- **Normal Quality**, the default, suits most textures.
- **High Quality** looks closer to the source and takes longer to import.
- **Low Quality** uses the same formats as Normal Quality on a desktop.
- **None** keeps every texel exact. Use it for an image your code reads with `PixelsOf`.

A compressed texture's sides are rounded up to a multiple of four.

### On Android

Phones use ASTC. A larger block uses less memory and keeps less detail:

| Texture | Low Quality | Normal Quality | High Quality |
| --- | --- | --- | --- |
| Default, or Single Channel | ASTC 8x8, 2 bits a texel | ASTC 6x6, 3.56 bits | ASTC 4x4, 8 bits |
| Normal Map | ASTC 8x8 | ASTC 4x4 | ASTC 4x4 |
| Sprite, or a Filter Mode of Point | ASTC 8x8 | ASTC 4x4 | ASTC 4x4 |

A transparent texture takes no more memory than an opaque one. **None** is RGBA8 or R8.

A side must be a multiple of the block size, so at 6x6 a 1024 texture imports at 1026. Sprites and pixel art use 4x4 at Normal Quality to keep their exact size. If rounding up would pass the Max Size, the side is rounded down instead, so 2048 at a Max Size of 2048 imports at 2046.

## Settings for each platform

The **Size and Compression** section has tabs for **Default**, **Desktop** (Windows, Linux and macOS), **Web**, **Android** and **iOS** (iPhone, iPad and the Simulator). A platform uses the Default's settings until you turn on its **Override for** switch. A tab that overrides shows a dot.

| Tab | Description |
| --- | --- |
| **Desktop** | Max Size and Compression. The editor's Scene and Game views use this tab. |
| **Web** | Max Size and Compression. A smaller Max Size makes the download smaller. |
| **Android** | Max Size, Compression and **Format**, which is **Automatic** (see [On Android](#on-android)) or a fixed **ASTC 4x4**, **5x5**, **6x6** or **8x8**. |
| **iOS** | The same as Android, set separately. |

Each tab has its own **Format** line. Showing the Android or iOS tab imports the texture for that platform, and the preview shows that import. **Apply** saves every tab.

Platform imports go in `cache/android`, `cache/ios` and `cache/web`. The first Android or iOS build imports every texture, and later builds only import what changed.

## Cubemaps

A cubemap is a sky made of six square faces. Set an image's **Texture Type** to **Cubemap**, and the import reads the faces by the image's shape:

| Image shape | Read as |
| --- | --- |
| Twice as wide as tall | An equirectangular panorama. The middle faces −Z, with +X to its right. |
| Four faces wide, three tall | A cross: −X, +Z, +X and −Z across the middle, +Y above +Z and −Y below it. |
| Three faces wide, four tall | A cross: +Y, then −X, +Z and +X, then −Y, then −Z upside down. |
| Six faces in a row or column | A strip: +X, −X, +Y, −Y, +Z and −Z. |

An image of another shape isn't imported, and the Inspector says why. The **Layout** line shows how the image was read.

Each face is a power of two, no larger than **Max Face Size**. A cubemap is stored as RGB9E5, which keeps light brighter than white from an HDR file. With mipmaps, a cubemap of 1024 a face takes 32 MB. Cubemaps have no compression, wrap or platform tabs.

The import also makes the light the sky gives the scene, for a [Skybox](cameras.md#skybox) with **Lights the Scene** on. This adds at most about 2 MB.

Only a camera's [Skybox](cameras.md#skybox) draws a cubemap. Sprite, material and UI slots don't accept one.

## Several images at once

Select several images in the Project panel to edit them together. A setting that differs between them shows a dash. A change applies to every image. **Apply** imports each image you changed, and **Revert** undoes them all.

**Sprite Mode** and **Pixels Per Unit** show only when every image is a sprite. The preview, the Format line and the Sprite Editor show for one image at a time.

## Textures in a built game

A build packs each texture as it was imported for its platform, so the game decodes nothing as it loads. A game run with `dotnet run` reads the source images instead, without compression or Max Size.

To load an image by name from code, make it addressable. Its key has the type `ImageAddress`:

```csharp
ImageId coin = context.Assets.LoadImage(Addresses.Icons.Coin);
```

See [Addresses and labels](../concepts/assets.md#addresses-and-labels) and [Build and run your game](../getting-started/build.md).

## Images from code

Your game can make its own images, such as a minimap, a noise texture or an atlas. A material's texture slot takes them like any other image.

### Make and change an image

`CreateImage` takes 8-bit RGBA pixels, row by row from the top left, up to 8192 on a side. It copies the pixels, so you can reuse your array. Pass `ImageColor.Linear` for data, such as a normal map or a mask.

```csharp
byte[] pixels = new byte[128 * 128 * 4];    // red, green, blue, alpha for each pixel
byte[] mask = new byte[128 * 128 * 4];
// ... fill them

ImageId minimap = context.Assets.CreateImage(128, 128, pixels);                   // colors, sRGB
ImageId holes = context.Assets.CreateImage(128, 128, mask, ImageColor.Linear);    // numbers
MaterialId screen = context.Assets.CreateMaterial(MaterialSpec.Default.WithTexture(minimap.Value));

// Later, as often as it changes, at any size:
context.Assets.UpdateImage(minimap, 128, 128, pixels);
```

`UpdateImage` keeps the image's color space and sampling. Every material using it draws the new pixels from the next frame. It also works on an image loaded from a file, which then stops following the file. To free an image, call `context.Assets.Release(image)`. It stays while a material uses it. See [Meshes and materials](meshes-and-materials.md).

### How it is drawn

An image made from pixels starts with bilinear filtering, repeating edges and no mipmaps. `SetImageSampling` changes that, and keeps it for later `UpdateImage` calls:

```csharp
context.Assets.SetImageSampling(atlas, new ImageSampling
{
    Filter = ImportFilter.Point,   // pixel art: the nearest texel
    Wrap = ImportWrap.Clamp,
    MipLevels = 5,                 // its own size and four smaller, then stop
});
```

| Property | Description |
| --- | --- |
| `Filter` | Point, Bilinear or Trilinear. |
| `Wrap` | Repeat, Clamp or Mirror. |
| `Anisotropy` | 1 to 16. Above 1 needs Bilinear or Trilinear. |
| `MipLevels` | How many levels, including full size. 1 for none, 0 for all. |

For an atlas, stop the mipmaps while a tile is still a few texels wide, so tiles don't bleed into each other: 5 levels for 16-texel tiles. `SetImageSampling` refuses an image loaded from a file, which uses its import settings.

### Read a texture's pixels

`PixelsOf` reads the full-size level of any image, as four bytes a texel. An imported texture is decoded from its compressed form, so you read what is drawn. To read the exact pixels you painted, set **Compression** to **None**. A Single Channel image reads as red.

```csharp
schedule.AddFlow("Atlas", async flow =>
{
    ImageId grass = flow.Assets.LoadImage(Addresses.Blocks.Grass);
    if (await flow.Loaded(grass) != AssetState.Loaded)
    {
        return;
    }

    ImagePixels read = flow.Assets.PixelsOf(grass);
    byte red = read.At(0, 0)[0];          // the top left texel: red, green, blue, alpha
    // ... copy read.Rgba into a larger array, then make the atlas of it with CreateImage
});
```

The image must have finished loading. Wait with `flow.Loaded` in a flow, or check `context.Assets.StateOf(image)` in a system. For noise to fill an image with, see [Random numbers and noise](../scripting/random.md).

## Notes

- An HDR or EXR file keeps light brighter than white only as a cubemap. As any other type, it's clipped to white.
- A normal map compressed as BC5 keeps only X and Y. Z is computed when drawn.
- The editor fills an image's fully transparent pixels with the nearest visible color, so filtered cut-outs don't get a dark or light rim. This skips images with sRGB off, normal maps and single-channel images.
- A cubemap set on a slot from code, or before its type changed, isn't drawn in a built game. The log says why.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Sprites](../2d/sprites.md)
- [Cameras](cameras.md#skybox)
- Scripting API: [ImportSettings](../../api/abyss.core.importsettings.md), [ImportTextureType](../../api/abyss.core.importtexturetype.md), [ImportCompression](../../api/abyss.core.importcompression.md), [ImportFilter](../../api/abyss.core.importfilter.md), [ImportWrap](../../api/abyss.core.importwrap.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ImageId](../../api/abyss.core.imageid.md), [ImageAddress](../../api/abyss.core.imageaddress.md), [ImageColor](../../api/abyss.core.imagecolor.md), [ImageSampling](../../api/abyss.core.imagesampling.md), [ImagePixels](../../api/abyss.core.imagepixels.md)
