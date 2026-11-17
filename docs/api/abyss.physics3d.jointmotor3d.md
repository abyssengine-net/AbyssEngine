# JointMotor3D

Enum in `Abyss.Physics3D`, from `Abyss.Physics3D`.

What a hinge's or a slider's motor does.

```csharp
public enum JointMotor3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Off` | 0 | Nothing: the joint moves as it is pushed. |
| `Speed` | 1 | Drives it at its Motor Speed, as hard as its most force or torque lets it. |
| `Target` | 2 | Drives it to its target angle or place and holds it there, as a spring of its Motor Frequency and Motor Damping Ratio would, as hard as its most force or torque lets it: a servo. |
