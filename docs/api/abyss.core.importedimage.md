# ImportedImage

Class in `Abyss.Core`, from `Abyss.Core`.

An image an importer makes ([`ImportContext.AddImage`](abyss.core.importcontext.md#addimage)): its pixels, how it is imported - as a texture's settings say, with each platform's compression as for any texture - and, for a sprite sheet, the slices it is cut into.

```csharp
public sealed class ImportedImage
```

## Remarks

Its settings are the importer's: the Inspector shows them and has none of its own, so one an artist should choose belongs in the importer's settings struct ([`ImportSettingsAttribute`](abyss.core.importsettingsattribute.md)).

## Constructors

### ImportedImage

```csharp
public ImportedImage(int width, int height, byte[] pixels)
```

An image of `pixels`, `width` by `height`.

**Parameters**

- `width`: How many pixels across.
- `height`: How many down.
- `pixels`: Its rows from its top, each pixel red, green, blue and alpha, a byte each, its alpha not multiplied in: four bytes a pixel.

**Exceptions**

- `ArgumentException`: A size of none, or pixels not four bytes for each of it.

## Properties

### Width

```csharp
public int Width { get; }
```

How many pixels across.

### Height

```csharp
public int Height { get; }
```

How many down.

### Pixels

```csharp
public byte[] Pixels { get; }
```

Its pixels, as [`ImportedImage`](abyss.core.importedimage.md#importedimage) takes them, for the importer to change before it adds it.

### Color

```csharp
public ImportColor Color { get; set; }
```

Whether its bytes are colors (sRGB) or numbers; see [`ImportColor`](abyss.core.importcolor.md).

### Filter

```csharp
public ImportFilter Filter { get; set; }
```

How it is sampled between its pixels: [`ImportFilter.Point`](abyss.core.importfilter.md) keeps pixel art sharp.

### Wrap

```csharp
public ImportWrap Wrap { get; set; }
```

What it shows past its edges.

### Mipmaps

```csharp
public ImportMipmaps Mipmaps { get; set; }
```

Whether smaller copies of it are made for drawing it far away.

### MaxSize

```csharp
public uint MaxSize { get; set; }
```

The longest side it is imported at, a power of two, or zero for [`ImportSettings.DefaultMaxSize`](abyss.core.importsettings.md#defaultmaxsize).

### Compression

```csharp
public ImportCompression Compression { get; set; }
```

How hard each platform's compression works on it.

### Type

```csharp
public ImportTextureType Type { get; set; }
```

What it is for: a picture, a normal map, a sprite or one channel; [`ImportedImage.Slice`](abyss.core.importedimage.md#slice) makes it a sprite.

**Exceptions**

- `ArgumentException`: A cubemap, which an importer makes of none, or anything but a sprite for an image it slices.

### PixelsPerUnit

```csharp
public float PixelsPerUnit { get; set; }
```

How many of its pixels make a world unit as a sprite draws it; see [`SpriteSheet.PixelsPerUnit`](abyss.core.spritesheet.md#pixelsperunit).

### Slices

```csharp
public IReadOnlyList<SpriteSlice> Slices { get; }
```

The slices it is cut into, in order.

## Methods

### Slice

```csharp
public void Slice(string name, int x, int y, int width, int height, Vector2 pivot = default, Vector4 border = default)
```

Cuts a slice of it, named `name`, which makes it a sprite: a Sprite Renderer can draw the slice, the Project panel shows it under its image, and it has a key of its own.

**Parameters**

- `name`: What it is called, among its image's slices: `Run0`.
- `x`: Its left edge, in pixels from the image's left.
- `y`: Its top edge, in pixels from the image's top.
- `width`: How wide.
- `height`: How tall.
- `pivot`: What it turns about and is placed by: zero at its middle, a half at an edge, up being up.
- `border`: How far in from each side a Sliced sprite's corners reach, in pixels: left, top, right, bottom.

**Exceptions**

- `ArgumentException`: A name of nothing or one used already, or a rectangle not inside the image.

### Read

```csharp
public static ImportedImage Read(string fullPath)
```

The picture file at `fullPath` - a PNG, JPEG, TGA, BMP or WebP - as an image of its pixels; one beside the file imported is read through [`ImportContext.Beside`](abyss.core.importcontext.md#beside), so a change to it imports the file again.

**Parameters**

- `fullPath`

**Exceptions**

- `AbyssException`: It cannot be read, or is no picture.
