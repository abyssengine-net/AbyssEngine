# SceneState

Enum in `Abyss.Core`, from `Abyss.Core`.

Where a scene is in being loaded and unloaded.

```csharp
public enum SceneState
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | No scene: one gone, or an id that never was one. |
| `Loading` | 1 | Being read and built; nothing of it is seen yet. |
| `Ready` | 2 | Built, and held until the game lets it be shown; nothing of it is seen yet. |
| `Active` | 3 | Shown: everything in it is seen, but what it switched off itself. |
| `Unloading` | 4 | Being despawned a slice at a time: hidden first, unless it goes gradually. |
