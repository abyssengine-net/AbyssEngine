# ImportTextureType

Enum in `Abyss.Core`, from `Abyss.Core`.

What a texture is for, which decides how its numbers are read and what it is imported as.

```csharp
public enum ImportTextureType : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | A picture: color as its sRGB setting says. |
| `NormalMap` | 1 | A normal map: numbers, whatever its sRGB setting says. |
| `Sprite` | 2 | A sprite or an interface's picture: color, drawn at its size, so no mipmaps and clamped as it starts. |
| `SingleChannel` | 3 | One channel, its red, as numbers, a byte a texel: a mask, a height, a roughness. |
| `Cubemap` | 4 | A sky: the six faces of a cube texture, cut from a panorama twice as wide as it is tall, a cross of faces or a strip of six, and kept as light brighter than white where the file holds it. |
