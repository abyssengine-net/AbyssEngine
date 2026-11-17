# MarkerShape

Enum in `Abyss.Core`, from `Abyss.Core`.

The shape a Particle Emitter a [`SceneMarker`](abyss.core.scenemarker.md) marks sends its particles out from, each with its numbers in [`SceneMarker.Area`](abyss.core.scenemarker.md#area) in the order given here.

```csharp
public enum MarkerShape : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Cone` | 0 | A cone: its angle in degrees, its radius and its thickness. |
| `Sphere` | 1 | A sphere: its radius and its thickness. |
| `Hemisphere` | 2 | A sphere's upper half: its radius and its thickness. |
| `Box` | 3 | A box: its width, its height and its depth. |
| `Circle` | 4 | A circle in the XY plane: its radius, its thickness and its arc in degrees. |
| `Edge` | 5 | A line along X: its length. |
| `Cylinder` | 6 | A Particle Force Field's cylinder, standing along its Y. |
