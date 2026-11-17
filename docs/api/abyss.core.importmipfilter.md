# ImportMipFilter

Enum in `Abyss.Core`, from `Abyss.Core`.

How each mipmap is made from the one above it.

```csharp
public enum ImportMipFilter : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportMipFilter.Box`](abyss.core.importmipfilter.md). |
| `Box` | 1 | The average of each two by two: soft, and what most textures want. |
| `Kaiser` | 2 | A Kaiser-windowed sinc: sharper as it shrinks, at a little ringing. |
