# CollisionDetection2D

Enum in `Abyss.Physics2D`, from `Abyss.Physics2D`.

How a body is kept from passing through what it meets: [`Rigidbody2D.CollisionDetection`](abyss.physics2d.rigidbody2d.md#collisiondetection).

```csharp
public enum CollisionDetection2D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Discrete` | 0 | Where it is at each step: cheap, and a fast small body can pass through a thin one. |
| `Continuous` | 1 | Along its way between steps too: a bullet's. |
