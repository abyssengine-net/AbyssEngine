# ImportMipmaps

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether an imported texture has a mipmap chain.

```csharp
public enum ImportMipmaps : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportMipmaps.On`](abyss.core.importmipmaps.md). |
| `On` | 1 | Every level down to one texel. |
| `Off` | 2 | The texture as it is and nothing smaller: a sprite's or an interface's, drawn at its size. |
