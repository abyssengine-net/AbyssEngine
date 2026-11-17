# AlphaKind

Enum in `Abyss.Core`, from `Abyss.Core`.

Which of Bevy's transparency rules a surface is drawn under.

```csharp
public enum AlphaKind : uint
```

## Remarks

The engine's own numbers, not Bevy's `AlphaMode`, whose discriminants are not promised and one of whose cases carries a threshold; that is [`MaterialSpec.AlphaCutoff`](abyss.core.materialspec.md#alphacutoff). Matched one for one against the engine's Rust enum.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Opaque` | 0 | Fully opaque, whatever the alpha channel says. |
| `Mask` | 1 | Fully opaque or fully invisible, decided against [`MaterialSpec.AlphaCutoff`](abyss.core.materialspec.md#alphacutoff). |
| `Blend` | 2 | Ordinary alpha blending. |
| `Premultiplied` | 3 | Blending, with the color channels already multiplied by alpha. |
| `AlphaToCoverage` | 4 | Coverage proportional to alpha, which needs multisampling to mean anything. |
| `Add` | 5 | Added to what is behind it, the way light is. |
| `Multiply` | 6 | Multiplied into what is behind it, the way a pigment is. |
