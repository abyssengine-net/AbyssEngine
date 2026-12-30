# Textures

A texture is an image the GPU draws with, on a material, as a sprite or in a UI.

## Image files

Put images anywhere in your project's `assets/` folder. The editor reads PNG, JPEG, BMP, TGA, WebP, Radiance HDR (`.hdr`) and OpenEXR (`.exr`). An animated WebP imports its first frame.

To draw with an image, drag it onto a material's texture slot (see [Meshes and materials](meshes-and-materials.md)), or set its **Texture Type** to **Sprite (2D and UI)** to draw it in 2D.

## Import settings

To change how an image imports:

1. Select it in the Project panel.
2. Change the settings in the Inspector.
3. Click **Apply**.

The editor imports the image into the `cache/` folder and leaves your file as it is (see [Importing](../concepts/assets.md#importing)).

**Apply** and **Revert** stay at the bottom of the settings. Under them, the preview shows the imported texture. The buttons on its row show its color or one channel, and the slider beside them shows one mipmap. Click the arrow at the start of the row to fold it away and give the settings more room. Folding it folds the preview of every kind of file.

### Texture

**Texture Type** says what the image is for. A sprite has no mipmaps and clamps at its edges. The other types have mipmaps and repeat.

| Texture Type | Use it for |
| --- | --- |
| **Default** | A picture, such as a base color or an emissive map. |
| **Normal Map** | A normal map. |
| **Sprite (2D and UI)** | An image drawn at its own size in 2D or in a UI. See [Sprites](../2d/sprites.md). |
| **Single Channel** | A mask, height map or roughness map. Only the red channel is kept. |
| **Cubemap** | A sky. See [Cubemaps](#cubemaps). |

**Texture Shape** is **2D** or **3D** for a Default or Single Channel texture. See [3D textures](#3d-textures).

Turn **sRGB (Color Texture)** off for an image that holds data, such as a metallic-roughness map or a mask.

### Mipmaps

**Generate Mipmaps** makes smaller copies of the texture, so distant surfaces don't shimmer, for a third more memory. Turn it off for an image drawn at its own size. **Mipmap Filtering** is **Box**, which is soft and suits most textures, or **Kaiser**, which is sharper.

### Sampling

| Property | Description |
| --- | --- |
| **Filter Mode** | **Point (no filter)** for pixel art, **Bilinear** to blend texels, or **Trilinear** to blend mipmaps too. |
| **Aniso Level** | 1 to 16. Higher keeps surfaces seen at a slant sharp. |
| **Wrap Mode** | Past the edges, **Repeat** tiles, **Clamp** stretches the edge, and **Mirror** tiles flipped. **Per Axis** sets **U**, left and right, and **V**, top and bottom, apart. A texture a model carries takes both from its file. |

### Size and Compression

| Property | Description |
| --- | --- |
| **Max Size** | The longest side. A larger image is scaled down, keeping its shape. |
| **Compression** | **None**, **Low Quality**, **Normal Quality** or **High Quality**. See [Compression](#compression). |
| **Format** | What the last import produced, such as `BC1 sRGB · 2048 × 2048 · 2.7 MB`. |

## Compression

A compressed texture takes a quarter or an eighth of the memory, with a little less detail. **Normal Quality**, the default, suits most textures. **High Quality** looks closer to the source and takes longer to import. Use **None** for an image your code reads with `PixelsOf`.

| Texture | None | Low or Normal Quality | High Quality |
| --- | --- | --- | --- |
| Default or Sprite, opaque | RGBA8, 4 bytes a texel | BC1, half a byte | BC7, 1 byte |
| Default or Sprite, transparent | RGBA8, 4 bytes | BC3, 1 byte | BC7, 1 byte |
| Normal Map | RGBA8, 4 bytes | BC5, 1 byte | BC5, 1 byte |
| Single Channel | R8, 1 byte | BC4, half a byte | BC4, half a byte |

A compressed texture's sides are rounded up to a multiple of four.

### On Android

Phones use ASTC. A larger block uses less memory and keeps less detail. **Low Quality** is ASTC 8x8 and **High Quality** is 4x4. **Normal Quality** is 6x6, or 4x4 for a normal map, a sprite or a Filter Mode of Point. A side must be a multiple of the block size, so at 6x6 a 1024 texture imports at 1026.

### A GPU without the format

When a GPU can't read a texture's compressed format, the game decodes the texture as it loads, so it still looks the same. A phone's browser can't read BC, which a web build uses, and a few Android phones can't read ASTC. A decoded texture takes 2 to 8 times the memory, and the log says so the first time it happens. Uncompressed textures and desktop browsers are unaffected.

## Settings for each platform

The **Size and Compression** section has tabs for **Default**, **Desktop**, **Web**, **Android** and **iOS**. A platform uses the Default's settings until you turn on its **Override for** switch.

| Tab | Description |
| --- | --- |
| **Desktop** | Windows, Linux and macOS. The editor's Scene and Game views use this tab. |
| **Web** | A smaller Max Size makes the download smaller. |
| **Android** | Adds **Format**, which is **Automatic** (see [On Android](#on-android)) or a fixed ASTC block size. |
| **iOS** | The same as Android, set separately. |

The first Android or iOS build imports every texture for that platform, and later builds only import what changed.

## Cubemaps

A cubemap is a sky made of six square faces. Set an image's **Texture Type** to **Cubemap**, and the import reads the faces by the image's shape:

| Image shape | Read as |
| --- | --- |
| Twice as wide as tall | An equirectangular panorama. The middle faces −Z, with +X to its right. |
| Four faces wide, three tall | A cross: −X, +Z, +X and −Z across the middle, +Y above +Z and −Y below it. |
| Three faces wide, four tall | A cross: +Y, then −X, +Z and +X, then −Y, then −Z upside down. |
| Six faces in a row or column | A strip: +X, −X, +Y, −Y, +Z and −Z. |

Each face is a power of two, no larger than **Max Face Size**. A cubemap keeps light brighter than white from an HDR file. Only a camera's [Skybox](cameras.md#skybox) draws a cubemap.

## 3D textures

A 3D texture is a stack of slices, such as the density of a [Fog Volume](cameras.md#fog-volume). Lay the slices out in one image as a grid, left to right and then top to bottom, the first slice at the top left. Every slice is the same size.

Set **Texture Shape** to **3D**, then set **Columns** and **Rows** to the grid. If the image holds a cube of square slices, the grid is filled in for you: a 2048 × 1024 image is read as 16 by 8 slices of 128 pixels.

A 3D texture is imported as it is, with no mipmaps, Max Size or compression. Use **Single Channel** for a density: one byte a texel, so 128 × 128 × 128 takes 2 MB. A 3D texture is at most 2048 texels on each side.

The preview shows a 3D texture as a cube of smoke, thicker where the channel shown is brighter. Drag across it to turn the cube. **Slice** shows one slice at a time.

A Fog Volume's **Density Texture**, a Particle Force Field's **Vector Field** and the **Shape Texture** and **Detail Texture** of [Clouds](clouds.md) take a 3D texture. From code, `World.LoadVolume` loads one.

## Noise textures

The editor can make noise textures itself, so you don't need an outside tool. In the Project panel, choose **+ ▸ Texture ▸ Noise Texture**. A noise texture is imported like any image: as **Single Channel** to start, and as a [3D texture](#3d-textures) when you set **Texture Shape** to **3D**.

Every noise texture tiles. Its edges meet with no seam, and so does a 3D one's depth, so you can repeat it or move it through a Fog Volume.

| Setting | Description |
| --- | --- |
| **Kind** | **Perlin** for smooth hills, **Value** for softer blobs, **Cellular** for round cells, and **Perlin-Cellular** for billowing clouds. **Curl** stores swirling directions in red, green and blue instead, for a Particle Force Field's [vector field](../effects/force-field.md#vector-fields); choosing it sets **Texture Type** to **Default**, which keeps all three. |
| **Width** and **Height** | The size in texels. A 3D noise texture is at most 256 on each side. |
| **Depth** | How deep a 3D noise texture is. |
| **Seed** | Which pattern of its kind. Change it to get another. |
| **Frequency** | How many cells fit across the longest side. Higher is finer. |
| **Fractal** | How layers of noise add up: **None**, **fBm**, **Ridged** or **Billow**. |
| **Octaves** | How many layers add up, each finer than the last. |
| **Lacunarity** | How many times finer each layer is: 2, 3 or 4. |
| **Gain** | How much fainter each layer is, from 0 to 1. |
| **Black Point** and **White Point** | Values below **Black Point** are black, and values above **White Point** are white. Raise **Black Point** for clear gaps between patches of fog. |
| **Invert** | Swaps black and white. Not used by **Curl**, nor are the black and white points. |

Click **Apply** to save the changes to the file and import the texture again, or **Revert** to drop them. A built game contains only the imported texture.

## Packed textures

A packed texture puts channels of other images into one texture. Use it when a shader wants several maps in one image, such as the Standard material's **Metallic Roughness Texture**, which reads roughness from green and metalness from blue. Many tools export these as separate gray images.

To make one, select the images in the Project panel, right-click and choose **Pack Textures**. Each image goes to the channel its name suggests: a roughness map to green, a smoothness or gloss map to green inverted, a metallic map to blue, and an occlusion or AO map to red. To start from an empty one, choose **+ ▸ Texture ▸ Packed Texture**. Either way it's imported with **sRGB (Color Texture)** off, since it holds data.

| Setting | Description |
| --- | --- |
| **Layout** | What the channels are named for: **Metallic-Roughness**, **Occlusion-Roughness-Metallic** or **Custom**. Only the names change. |
| **Red**, **Green**, **Blue** and **Alpha** | The image each channel reads. Drop one on the slot or pick it with the button. |
| **Source Channel** | Which channel of that image to read: **Gray**, **Red**, **Green**, **Blue** or **Alpha**. **Gray** is the image's brightness. |
| **Invert** | Reads one minus the value, so a smoothness map becomes roughness. |
| **Value** | What a channel with no image holds, from 0 to 1. |

The packed texture is as large as its largest image. Smaller images are stretched to fit. Values are taken as the image stores them. A packed texture is imported again whenever one of its images changes, and still finds an image you move or rename. Click **Apply** to save the changes and import it again. A built game contains only the packed texture, and its images only if something else uses them.

An FBX or OBJ model whose materials link separate roughness and metalness images packs them on import by itself (see [Models](models.md#materials)).

## Several images at once

Select several images in the Project panel to edit their settings together.

## Textures in a built game

A built game uses each texture as imported for its platform. A game run with `dotnet run` reads the source images instead, without compression or Max Size, and draws no noise or packed textures.

To load an image by name from code, make it addressable (see [Addresses and labels](../concepts/assets.md#addresses-and-labels)):

```csharp
ImageId coin = context.Assets.LoadImage(Addresses.Icons.Coin);
```

## Images from code

### Make and change an image

Your game can make its own images, such as a minimap or an atlas. `CreateImage` takes 8-bit RGBA pixels, row by row from the top left, up to 8192 on a side. Pass `ImageColor.Linear` for data, such as a normal map or a mask. `UpdateImage` changes the pixels, and every material using the image draws them from the next frame.

```csharp
byte[] pixels = new byte[128 * 128 * 4];    // red, green, blue, alpha for each pixel
ImageId minimap = context.Assets.CreateImage(128, 128, pixels);
MaterialId screen = context.Assets.CreateMaterial(MaterialSpec.Default.WithTexture(minimap.Value));

// Later, as often as it changes:
context.Assets.UpdateImage(minimap, 128, 128, pixels);
```

To free an image, call `context.Assets.Release(image)`. It stays while a material uses it.

### How it is drawn

An image made from pixels starts with bilinear filtering, repeating edges and no mipmaps. `SetImageSampling` changes that:

```csharp
context.Assets.SetImageSampling(atlas, new ImageSampling
{
    Filter = ImportFilter.Point,
    Wrap = ImportWrap.Clamp,
    MipLevels = 5,
});
```

`Filter` and `Wrap` take the same choices as the import settings. `Anisotropy` goes from 1 to 16, and above 1 needs Bilinear or Trilinear. `MipLevels` counts the full size, so 1 is none and 0 is all. For an atlas, stop the mipmaps while a tile is still a few texels wide, so tiles don't bleed into each other: 5 levels for 16-texel tiles.

### Read a texture's pixels

`PixelsOf` reads the full-size level of an image that has finished loading, as four bytes a texel. An imported texture is read as it's drawn, so set **Compression** to **None** to read the exact pixels you painted.

```csharp
ImageId grass = flow.Assets.LoadImage(Addresses.Blocks.Grass);
if (await flow.Loaded(grass) == AssetState.Loaded)
{
    ImagePixels read = flow.Assets.PixelsOf(grass);
    byte red = read.At(0, 0)[0];   // the top left texel: red, green, blue, alpha
}
```

For noise to fill an image with, see [Random numbers and noise](../scripting/random.md).

## Notes

- An HDR or EXR file keeps light brighter than white only as a cubemap. As any other type, it's clipped to white.

## See also

- [Meshes and materials](meshes-and-materials.md)
- [Sprites](../2d/sprites.md)
- [Cameras](cameras.md#skybox)
- Scripting API: [ImportSettings](../../api/abyss.core.importsettings.md), [ImportTextureType](../../api/abyss.core.importtexturetype.md), [ImportCompression](../../api/abyss.core.importcompression.md), [ImportFilter](../../api/abyss.core.importfilter.md), [ImportWrap](../../api/abyss.core.importwrap.md), [AssetAccess](../../api/abyss.core.assetaccess.md), [ImageId](../../api/abyss.core.imageid.md), [ImageAddress](../../api/abyss.core.imageaddress.md), [ImageColor](../../api/abyss.core.imagecolor.md), [ImageSampling](../../api/abyss.core.imagesampling.md), [ImagePixels](../../api/abyss.core.imagepixels.md)
