# ImportedFormat

Enum in `Abyss.Core`, from `Abyss.Core`.

What the GPU is given of an imported texture.

```csharp
public enum ImportedFormat : uint
```

## Remarks

The block formats are BC's, four by four texels a block, and ASTC's, a phone's, four by four to eight by eight in sixteen bytes, which the hardware decodes as it samples.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Rgba8Srgb` | 1 | Four bytes a texel, sRGB-encoded color the hardware decodes. |
| `Rgba8` | 2 | Four bytes a texel, numbers a shader reads. |
| `R8` | 3 | One byte a texel, a single channel's numbers. |
| `Bc1Srgb` | 4 | Eight bytes a block, opaque sRGB color. |
| `Bc1` | 5 | Eight bytes a block, opaque color as numbers. |
| `Bc3Srgb` | 6 | Sixteen bytes a block, sRGB color and its alpha. |
| `Bc3` | 7 | Sixteen bytes a block, color and alpha as numbers. |
| `Bc4` | 8 | Eight bytes a block, one channel. |
| `Bc5` | 9 | Sixteen bytes a block, a normal map's X and Y, its Z made from them. |
| `Bc7Srgb` | 10 | Sixteen bytes a block, sRGB color and alpha, nearer the picture than BC3. |
| `Bc7` | 11 | Sixteen bytes a block, color and alpha as numbers. |
| `Astc4x4Srgb` | 12 | Sixteen bytes a block of four by four, sRGB color and alpha. |
| `Astc4x4` | 13 | Sixteen bytes a block of four by four, numbers. |
| `Astc5x5Srgb` | 14 | Sixteen bytes a block of five by five, sRGB color and alpha. |
| `Astc5x5` | 15 | Sixteen bytes a block of five by five, numbers. |
| `Astc6x6Srgb` | 16 | Sixteen bytes a block of six by six, sRGB color and alpha. |
| `Astc6x6` | 17 | Sixteen bytes a block of six by six, numbers. |
| `Astc8x8Srgb` | 18 | Sixteen bytes a block of eight by eight, sRGB color and alpha. |
| `Astc8x8` | 19 | Sixteen bytes a block of eight by eight, numbers. |
| `Rgb9e5` | 20 | Four bytes a texel, light as three nine-bit numbers sharing a five-bit exponent, brighter than white kept: a cubemap's. |
