# ImageColor

Enum in `Abyss.Core`, from `Abyss.Core`.

What the numbers in an image made from pixels are.

```csharp
public enum ImageColor : uint
```

## Remarks

A color is stored as a screen shows it, sRGB, and the GPU makes it linear as it reads; a normal map or mask is numbers, which that would bend. A file says which; pixels made in code do not, so the call does.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Srgb` | 0 | Colors somebody sees: a picture, a base color, an emissive color. |
| `Linear` | 1 | Numbers that are not colors: a normal map, roughness, a mask. |
