# MarkerKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a [`SceneMarker`](abyss.core.scenemarker.md) marks.

```csharp
public enum MarkerKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `DirectionalLight` | 0 | A directional light, shining one way everywhere, as the sun does. |
| `PointLight` | 1 | A point light. |
| `SpotLight` | 2 | A spot light. |
| `Camera` | 3 | A camera. |
| `AudioSource` | 4 | An Audio Source, its distances in [`SceneMarker.Near`](abyss.core.scenemarker.md#near) and [`SceneMarker.Far`](abyss.core.scenemarker.md#far). |
| `UiPanel` | 5 | A UI Panel, its rectangle in [`SceneMarker.Area`](abyss.core.scenemarker.md#area): left, bottom, right, top in its own space. |
| `ParticlePlane` | 6 | A Particle Plane, its rectangle in [`SceneMarker.Area`](abyss.core.scenemarker.md#area): its least X and Z, then its most, in its own XZ plane; all nought for one that goes on for ever. |
| `ParticleEmitter` | 7 | A Particle Emitter, the shape its particles come from in [`SceneMarker.Shape`](abyss.core.scenemarker.md#shape) and its numbers in [`SceneMarker.Area`](abyss.core.scenemarker.md#area), in the emitter's own units. |
| `Trail` | 8 | A Trail, where its entity is, drawn flat or not as [`SceneMarker.Flat`](abyss.core.scenemarker.md#flat) says. |
| `Line` | 9 | A Line, where its entity is, drawn flat or not as [`SceneMarker.Flat`](abyss.core.scenemarker.md#flat) says. |
| `ParticleForceField` | 10 | A Particle Force Field, its shape in [`SceneMarker.Shape`](abyss.core.scenemarker.md#shape) - a sphere, a hemisphere, a cylinder or a box - and its Start Range, End Range and Length in [`SceneMarker.Area`](abyss.core.scenemarker.md#area), in its own units. |
| `PointLight2D` | 11 | A Point Light 2D, its radius in [`SceneMarker.Range`](abyss.core.scenemarker.md#range) and its inner radius, outer angle and inner angle, in degrees, in [`SceneMarker.Area`](abyss.core.scenemarker.md#area); it shines in the world's XY plane, about its entity's up. |
| `GlobalLight2D` | 12 | A Global Light 2D. |
| `CameraBounds2D` | 13 | A Camera Bounds 2D, its box in [`SceneMarker.Area`](abyss.core.scenemarker.md#area) about where it is: left, bottom, right, top, in world units, its entity's scale with it, turned nowhere. |
| `FogVolume` | 14 | A Fog Volume: a box a unit across about where it is, turned as its entity is, its size its entity's scale in the world, [`SceneMarker.Scale`](abyss.core.scenemarker.md#scale). |
| `CameraShot` | 15 | A Camera Shot, where it would put a camera: while the game is edited, as play starts it, and while it plays, where it is. Its field of view is [`SceneMarker.Angle`](abyss.core.scenemarker.md#angle), as wide as [`SceneMarker.Aspect`](abyss.core.scenemarker.md#aspect) says; a Third Person shot's distance is [`SceneMarker.Range`](abyss.core.scenemarker.md#range) and its pivot the first three of [`SceneMarker.Area`](abyss.core.scenemarker.md#area), and a Range of zero is no Third Person. |
| `Spline` | 16 | A Spline, where its entity is; its curve is among what the engine draws with its gizmos. |
