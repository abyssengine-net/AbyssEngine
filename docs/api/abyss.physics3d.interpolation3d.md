# Interpolation3D

Enum in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Whether a body is drawn between fixed steps: [`Rigidbody3D.Interpolate`](abyss.physics3d.rigidbody3d.md#interpolate).

```csharp
public enum Interpolation3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | Drawn where the last step put it. |
| `Interpolate` | 1 | Drawn between where the last two steps put it, smooth at any frame rate, a step behind. |
