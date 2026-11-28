# SpriteMode

Enum in `Abyss.Core`, from `Abyss.Core`.

How an image of the Sprite type is drawn: whole, or cut into slices - its Sprite Mode.

```csharp
public enum SpriteMode
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Single` | 0 | Whole: a sprite drawing it draws all of it. |
| `Multiple` | 1 | Cut into slices, each drawn by a sprite of its own. |
