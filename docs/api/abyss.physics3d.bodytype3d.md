# BodyType3D

Enum in `Abyss.Physics3D`, from `Abyss.Physics3D`.

How a body moves: [`Rigidbody3D.Type`](abyss.physics3d.rigidbody3d.md#type).

```csharp
public enum BodyType3D
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Dynamic` | 0 | Moved by gravity, by what it meets and by forces. |
| `Kinematic` | 1 | Moved by its velocity alone, as code sets it; pushes what is dynamic and is not pushed. |
| `Static` | 2 | Not moved by physics at all: ground and walls. |
