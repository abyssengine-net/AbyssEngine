# SceneDraw

Enum in `Abyss.Core`, from `Abyss.Core`.

How the editor's Scene panel draws the scene. The Game view, and a game on its own, draw as the game says, whichever this is.

```csharp
public enum SceneDraw : uint
```

## Remarks

Numbered as `abyss_core::scene_draw` numbers them.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Shaded` | 0 | As the game draws it. |
| `Wireframe` | 1 | Every edge of every triangle, and nothing else, every edge showing through. |
| `ShadedWireframe` | 2 | As the game draws it, with every edge over it. |
