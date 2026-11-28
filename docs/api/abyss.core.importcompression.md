# ImportCompression

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether an imported texture is block-compressed, and how well.

```csharp
public enum ImportCompression : uint
```

## Remarks

Kept on the GPU in 4x4 texel blocks of fixed size, decoded as sampled: a quarter or an eighth of the memory, at some detail. The format follows from its type and whether it has alpha.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportCompression.NormalQuality`](abyss.core.importcompression.md). |
| `Uncompressed` | 1 | Every texel as it was made, four bytes each, or one for a single channel. |
| `LowQuality` | 2 | The smallest format for the texture: on a desktop the one [`ImportCompression.NormalQuality`](abyss.core.importcompression.md) picks, and on a phone ASTC 8x8. |
| `NormalQuality` | 3 | BC1 for color, BC3 with alpha, BC5 for a normal map, BC4 for a single channel; on a phone ASTC 6x6, or 4x4 for a normal map, a sprite and a texture drawn by its nearest texel. |
| `HighQuality` | 4 | BC7 for color, with alpha or without: BC3's memory, nearer the picture; on a phone ASTC 4x4. |
