# FogFalloff

Enum in `Abyss.Core`, from `Abyss.Core`.

How a camera's fog thickens with distance.

```csharp
public enum FogFalloff : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Linear` | 0 | None at [`CameraFog.Start`](abyss.core.camerafog.md#start), all of it at [`CameraFog.End`](abyss.core.camerafog.md#end), evenly between: what hides where a world is drawn to. |
| `Exponential` | 1 | Thickening faster the nearer it is, by [`CameraFog.Density`](abyss.core.camerafog.md#density): haze. |
| `ExponentialSquared` | 2 | Clear near, then thick: mist, water. |
