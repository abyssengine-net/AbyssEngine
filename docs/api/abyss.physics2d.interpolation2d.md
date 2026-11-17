# Interpolation2D

Enum in `Abyss.Physics2D`, from `Abyss.Physics2D`.

Whether a body is drawn between fixed steps: [`Rigidbody2D.Interpolate`](abyss.physics2d.rigidbody2d.md#interpolate).

```csharp
public enum Interpolation2D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | Drawn where the last step put it. |
| `Interpolate` | 1 | Drawn between where the last two steps put it, smooth at any frame rate, a step behind. |
