# WebPage

Enum in `Abyss.Core`, from `Abyss.Core`.

The page a game built for the web plays on: one of the engine's, or its own.

```csharp
public enum WebPage
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Minimal` | 0 | Black, its name and a thin bar, then the game in the whole window. |
| `Branded` | 1 | Its icon and name on its own colors, a rounded bar and how far along it is, then the game in the whole window. |
| `Framed` | 2 | The game in a box at its shape on a page of its own colors, its name above and a Fullscreen button. |
| `ClickToPlay` | 3 | Loaded, it waits for a press of Play, so the game's sound starts with its first frame. |
| `Own` | 4 | The game's own, its `web/index.html`. |
