# CollisionDetection3D

Enum in `Abyss.Physics3D`, from `Abyss.Physics3D`.

How a body is kept from passing through what it meets: [`Rigidbody3D.CollisionDetection`](abyss.physics3d.rigidbody3d.md#collisiondetection).

```csharp
public enum CollisionDetection3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Discrete` | 0 | Where it is at each step: cheap, and a fast small body can pass through a thin one. |
| `Continuous` | 1 | Along its way between steps too: a bullet's. |
