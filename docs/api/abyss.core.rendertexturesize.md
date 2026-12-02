# RenderTextureSize

Enum in `Abyss.Core`, from `Abyss.Core`.

How a render texture is sized.

```csharp
public enum RenderTextureSize
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Fixed` | 0 | So many pixels across and down: [`RenderTextureFile.Width`](abyss.core.rendertexturefile.md#width) by [`RenderTextureFile.Height`](abyss.core.rendertexturefile.md#height). |
| `Screen` | 1 | A share of the screen's size, [`RenderTextureFile.Scale`](abyss.core.rendertexturefile.md#scale), made again as the screen changes size. |
