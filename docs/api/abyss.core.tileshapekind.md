# TileShapeKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What of its cell a tile of a slice fills: all of it, what of its art shows, or shapes drawn on it.

```csharp
public enum TileShapeKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Full` | 0 | The whole cell. |
| `Traced` | 1 | What of the slice's art shows, its pixels whose alpha is above a tenth, outlined. |
| `Drawn` | 2 | Shapes drawn on the slice by hand, each filled. |
