# ImportFilter

Enum in `Abyss.Core`, from `Abyss.Core`.

How a texture is sampled when a pixel covers more or fewer than one texel.

```csharp
public enum ImportFilter : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportFilter.Bilinear`](abyss.core.importfilter.md). |
| `Point` | 1 | The nearest texel and the nearest mipmap: what pixel art wants and smoothing destroys. |
| `Bilinear` | 2 | Blended between texels, and the nearest mipmap. |
| `Trilinear` | 3 | Blended between texels and between mipmaps. |
