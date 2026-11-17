# Freeze3D

Enum in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Which ways a body never moves or turns, along and about the world's axes: [`Rigidbody3D.Freeze`](abyss.physics3d.rigidbody3d.md#freeze). A body frozen every way is moved as a kinematic one is, by code alone.

```csharp
public enum Freeze3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | It moves and turns every way. |
| `PositionX` | 1 | It never moves along X. |
| `PositionY` | 2 | It never moves along Y. |
| `PositionZ` | 4 | It never moves along Z. |
| `RotationX` | 8 | It never turns about X. |
| `RotationY` | 16 | It never turns about Y. |
| `RotationZ` | 32 | It never turns about Z. |
