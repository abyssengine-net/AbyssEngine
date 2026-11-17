# MarkerProjection

Enum in `Abyss.Core`, from `Abyss.Core`.

How a camera a [`SceneMarker`](abyss.core.scenemarker.md) marks projects.

```csharp
public enum MarkerProjection : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Other` | 0 | Not a camera, or one projecting some way of its own. |
| `Perspective` | 1 | With perspective: what is further away is smaller. |
| `Orthographic` | 2 | Orthographically: what is further away is the same size. |
| `Pixel` | 3 | Orthographically, as a Pixel Perfect Camera: what it sees is the engine's own, from its Reference Resolution, so nothing drags it. |
