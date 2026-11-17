# ImportColor

Enum in `Abyss.Core`, from `Abyss.Core`.

What the numbers in an image file mean.

```csharp
public enum ImportColor : uint
```

## Remarks

A base color holds colors encoded for an eye; a normal, roughness or mask map holds numbers a shader computes with. No image format records which, and reading one as the other is the common mistake.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `AsFormat` | 0 | Let the format decide, which is sRGB for everything the engine cannot tell. |
| `Srgb` | 1 | Color somebody chose: the bytes are sRGB-encoded and the hardware decodes them. |
| `Linear` | 2 | Numbers a shader reads: the bytes are the values, untouched. |
