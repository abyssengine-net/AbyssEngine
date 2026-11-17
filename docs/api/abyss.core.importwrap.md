# ImportWrap

Enum in `Abyss.Core`, from `Abyss.Core`.

What a texture does outside its own edges.

```csharp
public enum ImportWrap : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | Nothing said, which is [`ImportWrap.Repeat`](abyss.core.importwrap.md). |
| `Clamp` | 1 | The edge texel goes on for ever. |
| `Repeat` | 2 | The texture tiles. |
| `Mirror` | 3 | The texture tiles, flipped every other time. |
