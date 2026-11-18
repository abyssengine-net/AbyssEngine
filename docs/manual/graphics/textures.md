# Textures

A texture is an image the GPU draws with: on a material, as a sprite or in an interface. This page covers the image files Abyss reads, each import setting and what it changes, the formats compression picks on each platform, cubemaps for a sky, and how a game makes and reads images of its own from code.

## Image files

Put images anywhere in your project's `assets/` folder. The editor reads these:

| Format | Extensions |
| --- | --- |
| PNG | `.png` |
| JPEG | `.jpg`, `.jpeg` |
| BMP | `.bmp` |
| TGA | `.tga` |
| WebP | `.webp`, lossy or lossless, with its alpha; an animated WebP imports its first frame |
| Radiance HDR | `.hdr`, light brighter than white, as a sky is shared |
| OpenEXR | `.exr`, the same |

An HDR file keeps light brighter than white only as a [cubemap](#cubemaps); imported as any other type, what is brighter than white is white.

In the Project panel, an image's tile is a small picture of it. Pixel art stays crisp there, each pixel enlarged whole. Drag an image onto a material's texture slot to draw with it (see [Meshes and materials](meshes-and-materials.md)), or set it to the Sprite type to draw it in 2D.

## How a texture is imported

Your image file stays as you painted it. What the GPU is given is imported from it into the project's `cache/` folder: no larger than its **Max Size**, with its mipmaps, and compressed. A texture is imported again only when its file or its settings change, in the background, and the scene swaps in the new import when it lands. [Importing](../concepts/assets.md#importing) explains the cache, the spinner on a tile and the status bar.

Pick an image in the Project panel and the Inspector shows its import settings, headed with its name and **texture importer**. Change them, then click **Apply** to import it again, or **Revert** to go back. The editor asks about settings you changed and did not apply before the Inspector shows something else, and before you quit.

A texture nobody has configured imports with mipmaps, at a Max Size of 2048, filtered bilinearly, repeating at its edges, and compressed at Normal Quality. Its sidecar holds only the settings you change, so the defaults never clutter a diff.

## The import settings

The settings are in four sections, each headed as below. A preview of the import follows them.

### Texture

**Texture Type** says what the image is for. Picking a type also sets the settings it starts with: a sprite gets no mipmaps and clamps at its edges, and every other type gets mipmaps and repeats.

| Texture Type | Use it for |
| --- | --- |
| **Default** | A picture: a material's base color, an emissive map |
| **Normal Map** | A normal map. Its numbers are read as numbers, never as color. |
| **Sprite (2D and UI)** | An image drawn at its own size in 2D or in an interface |
| **Single Channel** | One channel of numbers, a byte a texel: a mask, a height map, a roughness map. Only the image's red is kept. |
| **Cubemap** | A sky: the six faces of a cube, made from a panorama, a cross or a strip. See [Cubemaps](#cubemaps). |

A sprite adds two settings here: **Sprite Mode**, **Single** for the whole image or **Multiple** to cut it into slices, and **Pixels Per Unit**, how many of its pixels make a meter. With Multiple, the **Sprite Editor** button opens the image to cut. [Sprites](../2d/sprites.md) covers both.

**sRGB (Color Texture)** is on for colors you see, which the GPU decodes from sRGB as it samples them. Turn it off for an image of numbers a shader reads, such as a metallic-roughness map or a mask. It is grayed for a Normal Map and a Single Channel, which are numbers either way.

### Mipmaps

Mipmaps are the texture again at half size, a quarter, and so on down to one texel, so a texture far away is drawn from a smaller level instead of shimmering. They take a third more memory.

| Setting | What it does |
| --- | --- |
| **Generate Mipmaps** | Makes every smaller level. Off for a sprite or an interface's image, which is drawn at its own size. |
| **Mipmap Filtering** | How each level is made from the one above: **Box**, the average of each two by two, soft and right for most textures; or **Kaiser**, sharper as it shrinks, at the cost of a little ringing. |

Mipmaps of color are made in linear light, so a checkerboard of black and white fades to the gray it looks like rather than a darker one. A repeating texture's mipmaps wrap at their edges as it does, so its smaller levels still tile.

### Sampling

| Setting | What it does |
| --- | --- |
| **Filter Mode** | **Point (no filter)** takes the nearest texel and the nearest mipmap, which pixel art wants. **Bilinear** blends between texels. **Trilinear** blends between texels and between mipmaps too, so the step from one mipmap to the next does not show. |
| **Aniso Level** | 1 to 16: how many samples a surface seen at a slant takes, which keeps a floor sharp into the distance. Grayed for Point. |
| **Wrap Mode** | What the texture does past its edges: **Repeat** tiles it, **Clamp** carries the edge texel on, and **Mirror** tiles it flipped every other time. |

A change of Filter Mode or Aniso Level applies at once, without importing again.

### Size and Compression

| Setting | What it does |
| --- | --- |
| **Max Size** | The longest side the import may have, from 32 to 8192. A larger image is brought down to it, keeping its shape: 4096 by 1024 at a Max Size of 2048 imports at 2048 by 512. |
| **Compression** | **None**, **Low Quality**, **Normal Quality** or **High Quality**. See [Compression](#compression). |
| **Format** | What the GPU was given at the last import, its size and its memory, such as `BC1 sRGB · 2048 × 2048 · 2.7 MB`. |

This section has a tab for each platform beside **Default**: **Desktop**, **Web** and **Android**. See [Settings for each platform](#settings-for-each-platform).

### The preview

Under **Apply** and **Revert** is the import itself, not the source, so you see what Max Size and compression did. The buttons above it show its color (**RGB**) or one channel as gray (**R**, **G**, **B** or **A**), and the slider picks a mipmap. The line under it gives its size beside the source's, its format, its mipmaps and its memory.

## Compression

A compressed texture is kept on the GPU in blocks of four by four texels, which the hardware decodes as it samples: a quarter or an eighth of the memory, for a little of its detail. The format follows from the texture's type, its Compression, and whether any of it is see-through:

| Texture | None | Low or Normal Quality | High Quality |
| --- | --- | --- | --- |
| Default or Sprite, every texel opaque | RGBA8, 4 bytes a texel | BC1, half a byte | BC7, 1 byte |
| Default or Sprite, with transparency | RGBA8, 4 bytes | BC3, 1 byte | BC7, 1 byte |
| Normal Map | RGBA8, 4 bytes | BC5, 1 byte | BC5, 1 byte |
| Single Channel | R8, 1 byte | BC4, half a byte | BC4, half a byte |

- **Normal Quality**, the default, suits most textures.
- **High Quality** keeps a picture nearer what you painted, for the same memory as BC3, and takes longer to import.
- **Low Quality** picks the same formats as Normal Quality, the smallest a desktop GPU has.
- **None** keeps every texel as you painted it. Use it where an image must stay exact, such as one your code reads with `PixelsOf`.

A normal map compressed as BC5 keeps only its X and Y, and its Z is worked out from them as it is drawn. A compressed texture's sides are brought up to a multiple of four, which the GPU requires.

### On Android

A phone's GPU samples none of the BC formats: it has ASTC. A game built for Android ships every texture imported again as ASTC, whose blocks are 16 bytes whatever their size, so a larger block keeps less of the picture in less memory:

| Texture | Low Quality | Normal Quality | High Quality |
| --- | --- | --- | --- |
| Default, or Single Channel | ASTC 8x8, 2 bits a texel | ASTC 6x6, 3.56 bits | ASTC 4x4, 8 bits |
| Normal Map | ASTC 8x8 | ASTC 4x4 | ASTC 4x4 |
| Sprite, or a Filter Mode of Point | ASTC 8x8 | ASTC 4x4 | ASTC 4x4 |

ASTC keeps alpha in the same block, so a see-through texture takes no more memory than an opaque one. None is RGBA8 or R8, as on a desktop.

The GPU needs a compressed texture's sides to be a multiple of its block. A side of 6 divides no power of two, so at Normal Quality a 1024 texture is imported at 1026. You will not see that on a surface in a scene, but you would in a sprite or pixel art, so those take 4x4 at Normal Quality and keep their sizes. Where growing a side would pass the Max Size, it is cut to the multiple below instead: 2048 at a Max Size of 2048 imports at 2046. A Normal Map takes 4x4, the memory BC5 takes on a desktop.

## Settings for each platform

The **Size and Compression** section has a tab for **Default** and one for each platform a game is built for: **Desktop** for Windows, Linux and macOS, **Web**, **Android**, and **iOS** for iPhones, iPads and the Simulator. Each platform takes the Default's Max Size and Compression until you turn on its **Override for** switch. The tab then starts from the Default's values and keeps its own from there. A tab that overrides shows a dot beside its name.

| Tab | What it changes |
| --- | --- |
| **Desktop** | Max Size and Compression for Windows, Linux and macOS. The editor runs on a desktop, so the Scene and Game views draw a texture as this tab says. |
| **Web** | Max Size and Compression for a game in a browser. A smaller Max Size here makes the game's download smaller. |
| **Android** | Max Size, Compression and **Format**: **Automatic**, the block its Compression picks (see [On Android](#on-android)), or **ASTC 4x4**, **5x5**, **6x6** or **8x8** whatever its Compression says. Format is grayed at a Compression of None. |
| **iOS** | The same as Android's, for iPhones and iPads, which sample ASTC as Android phones do, and for the Simulator, which samples no BC format. A texture can be given a finer block for iOS than for Android, or the other way round. |

Each platform's tab has its own **Format** line: what that platform's GPU is given, its size and its memory, such as `ASTC 6x6 sRGB · 1026 × 1026 · 2.4 MB`. Showing the Android or iOS tab imports the texture for that platform in the background, and the preview shows that import while the tab is shown, so you can see what a phone draws before you build. **Apply** writes every tab's settings with the rest.

A platform's imports are kept in its own folder of `cache/`, `cache/android`, `cache/ios` and `cache/web`, and stay there between builds. The first build for Android or iOS imports every texture, a model's own textures too; a build after it imports only what changed. A desktop build ships the editor's own imports as they are.

## Cubemaps

A cubemap is a sky: six square faces round the camera, which the GPU samples as one cube texture. Set an image's **Texture Type** to **Cubemap**, and its import cuts the six faces out of it by its shape:

| The image | Read as |
| --- | --- |
| Twice as wide as it is tall | A panorama, equirectangular, as a sky photographed all round is shared. Its middle is straight ahead, along −Z, where a camera looks, with +X to its right; its left and right edges are behind. |
| Four faces wide and three tall | A cross: −X, +Z, +X and −Z across its middle, +Y above +Z and −Y below it. |
| Three faces wide and four tall | A cross: +Y, then −X, +Z and +X, then −Y, then −Z at the bottom, upside down. |
| Six faces in a row or a column | A strip: +X, −X, +Y, −Y, +Z and −Z. |

An image of any other shape is not imported, and the Inspector says why, with its size. Its **Layout** line says which of these the image was read as, and its size.

Each face is as large as the image holds one, a quarter of a panorama's width, no larger than its **Max Face Size**, and a power of two at or below both, so each mipmap is half the one before. A cubemap is kept as RGB9E5 on every platform: three numbers sharing an exponent, four bytes a texel, so light brighter than white in an HDR file is kept, as a sun's is. An 8-bit image is color as its **sRGB** setting says. A cubemap has no compression or wrap to choose, and no platform tabs. With its mipmaps, a cubemap of 1024 a face takes 32 MB.

The preview lays the six faces out as a cross four faces wide and three tall, as above, light brighter than white shown white.

The import also makes the light the sky gives a scene, for a [Skybox](cameras.md#skybox) that lights what its camera sees: a soft cube 32 pixels a face, the light a matte surface gets facing each way, and a cube as large as the sky's faces, at most 256 a face, whose smaller mipmaps hold the sky as rougher and rougher surfaces reflect it. Both are worked out when the image is imported, so a game draws them with no work of its own, in a browser too, and they take at most about 2 MB beside the sky, whatever its size.

Only a camera's [Skybox](cameras.md#skybox) draws a cubemap. A sprite's, a material's or an interface's slot doesn't list an image set to Cubemap, and doesn't take one dropped on it. One given it anyway, before its Texture Type changed or from code, is drawn flat from its source file in the editor, or keeps the picture it had where it was drawn before the change, and isn't drawn at all in a built game; the log says why. An HDR file can't be drawn flat at all.

## Transparent edges

The clear pixels of an image with transparency still hold a color nobody sees, often white or black. A smoothly filtered texture blends that color into the edge beside them, which draws a light or dark rim round a cut-out, in every mipmap.

So when an image of color has transparency, the import gives each fully clear pixel the color of what shows nearest it, keeping it clear, and its mipmaps and a Max Size brought down weigh each pixel's color by how much of it shows. You do not have to paint the clear pixels yourself. An image with sRGB off, a normal map and a single channel are left as they are, as their alpha may be any number.

## Several images at once

Pick several images in the Project panel, and nothing else, to edit their settings together. The Inspector is headed with how many and names them. Each setting shows the first image's value, and a dash where any of the others differs. A change is made in every image, each taking what its own type brings, so making them all Sprite takes the mipmaps off each. **Apply** writes every image you changed and imports each again, and **Revert** puts every one back.

**Sprite Mode** and **Pixels Per Unit** show once every image picked is a sprite. A platform's tab works the same way: its switch and settings show the first image's, a dash where another's differ, and a change is made in each. The preview, the Format line and the Sprite Editor are shown only for one image at a time.

## Textures in a built game

A build packs each texture as it was imported for its platform, mipmaps and compressed blocks included, so a built game decodes nothing as it loads. Only the editor imports: a game played from its folders with `dotnet run` reads its images from their source files instead, filtered and wrapped as their settings say, but neither compressed nor brought down to their Max Size.

An image your code loads by name has to be addressable, and its key has the type `ImageAddress`:

```csharp
ImageId coin = context.Assets.LoadImage(Addresses.Icons.Coin);
```

See [Addresses and labels](../concepts/assets.md#addresses-and-labels) for keys, and [Build and run your game](../getting-started/build.md) for what a build writes.

## Pictures from pixels

A game can also draw pictures of its own: a minimap, a noise texture, a color ramp, an atlas composed from several images. Such an image is an ordinary one: a material's texture slot takes it, and changing its pixels changes it for every material drawn with it.

### Make and change an image

`CreateImage` takes 8-bit RGBA pixels, four bytes a pixel, row by row from the top left, up to 8192 on a side. The pixels are copied, so your array is yours again once it returns. Say `ImageColor.Linear` for numbers rather than colors, such as a normal map or a mask.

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

`UpdateImage` keeps what the image is, sRGB or linear, and how it is drawn. Every material using the image draws the new pixels from the next frame. It works on an image loaded from a file too, which is then no longer that file's. When you no longer need an image, `context.Assets.Release(image)` lets it go; it stays while a material still uses it. [Meshes and materials](meshes-and-materials.md) covers materials and giving them to entities.

### How it is drawn

An image made from pixels starts blended, tiled and with no mipmaps. `SetImageSampling` says otherwise, and keeps saying it for every pixels `UpdateImage` gives it later:

```csharp
context.Assets.SetImageSampling(atlas, new ImageSampling
{
    Filter = ImportFilter.Point,   // pixel art: the nearest texel
    Wrap = ImportWrap.Clamp,
    MipLevels = 5,                 // its own size and four smaller, then stop
});
```

| Field | What it says |
| --- | --- |
| `Filter` | Point, Bilinear or Trilinear, as Filter Mode does |
| `Wrap` | Repeat, Clamp or Mirror, as Wrap Mode does |
| `Anisotropy` | 1 to 16, as Aniso Level does; more than 1 needs a blended filter |
| `MipLevels` | How many levels, its own counted: 1 for no mipmaps, 0 for every level down to one texel |

The mipmaps are made from its pixels each time, each level the average of the two by two above it in linear light, weighted by alpha so a cut-out's clear pixels do not darken its edge. An atlas of tiles stops its mipmaps while a tile is still a few texels wide, so tiles never run into each other: 5 levels for tiles of 16. An image loaded from a file is drawn as its import settings say, and `SetImageSampling` refuses it.

### Read a texture's pixels

`PixelsOf` reads the first level of any image, made in code or loaded from a file, as four bytes a texel. An imported texture is decoded from its compressed blocks, so what you read is what is drawn, in the editor and in a built game alike. Import an image with Compression set to **None** to read the very pixels you painted. A single channel reads as its red.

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

A load must have finished before `PixelsOf`: wait for it in a flow with `flow.Loaded`, or check `context.Assets.StateOf(image)` in a system. For smooth noise to fill an image with, see [Random numbers and noise](../scripting/random.md).

## In the Scripting API

- [ImportSettings](../../api/abyss.core.importsettings.md): a file's import settings, with [ImportTextureType](../../api/abyss.core.importtexturetype.md), [ImportCompression](../../api/abyss.core.importcompression.md), [ImportFilter](../../api/abyss.core.importfilter.md) and [ImportWrap](../../api/abyss.core.importwrap.md).
- [AssetAccess](../../api/abyss.core.assetaccess.md): `CreateImage`, `UpdateImage`, `SetImageSampling`, `PixelsOf`, `LoadImage` and `LoadCubemap` from a system or a flow.
- [ImageId](../../api/abyss.core.imageid.md) and [ImageAddress](../../api/abyss.core.imageaddress.md): an image loaded or made, and the key an addressable one is loaded by.
- [ImageColor](../../api/abyss.core.imagecolor.md), [ImageSampling](../../api/abyss.core.imagesampling.md) and [ImagePixels](../../api/abyss.core.imagepixels.md): what an image's numbers are, how it is drawn, and its pixels read back.
