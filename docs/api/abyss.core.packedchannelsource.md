# PackedChannelSource

Enum in `Abyss.Core`, from `Abyss.Core`.

Which channel of its image a packed texture's channel reads.

```csharp
public enum PackedChannelSource
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Gray` | 0 | Its luma: red, green and blue weighed as Rec. 709 weighs them, which a gray image's are each. |
| `Red` | 1 | Its red. |
| `Green` | 2 | Its green. |
| `Blue` | 3 | Its blue. |
| `Alpha` | 4 | Its alpha, one where it has none. |
