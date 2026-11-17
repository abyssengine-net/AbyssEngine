# LightKind

Enum in `Abyss.Core`, from `Abyss.Core`.

Which kind of light a [`SceneLight`](abyss.core.scenelight.md) is.

```csharp
public enum LightKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Directional` | 0 | A directional light, the sun: shining one way everywhere, its strength in lux. |
| `Point` | 1 | A point light, shining every way from where it is, its strength in lumens. |
| `Spot` | 2 | A spot light, shining in a cone, its strength in lumens. |
