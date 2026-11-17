# ImportFormat

Enum in `Abyss.Core`, from `Abyss.Core`.

The block a texture imported for a phone takes, where its platform's tab names one: its Format.

```csharp
public enum ImportFormat : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Automatic` | 0 | The block its Compression picks: 8x8 at low quality, 4x4 at high, 6x6 at normal, or 4x4 for a normal map, a sprite or a texture drawn by its nearest texel. |
| `Astc4x4` | 1 | ASTC 4x4, eight bits a texel. |
| `Astc5x5` | 2 | ASTC 5x5, 5.12 bits a texel. |
| `Astc6x6` | 3 | ASTC 6x6, 3.56 bits a texel. |
| `Astc8x8` | 4 | ASTC 8x8, two bits a texel. |
