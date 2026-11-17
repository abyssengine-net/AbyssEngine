# PlacedSprite

Enum in `Abyss.Core`, from `Abyss.Core`.

What a picked entity's sprite is, as the Rect tool stretches it.

```csharp
public enum PlacedSprite : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | It has no sprite. |
| `Sprite` | 1 | It has a sprite. |
| `SizedDraw` | 2 | Its sprite is drawn Sliced, Tiled or Scaled, across its size, so it is stretched by its size rather than its scale. |
| `SizeGiven` | 4 | Its sprite is given a size, rather than drawn at its image's. |
| `Slice` | 8 | It draws a slice of an image cut into them, whose own pivot it is placed by. |
