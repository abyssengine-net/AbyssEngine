# GameViewDraw

Delegate in `Abyss.Core`, from `Abyss.Core`.

What a plugin draws over the Game view, once a frame while it shows the game; see [`Schedule.GameViewOverlay`](abyss.core.schedule.md#gameviewoverlay).

```csharp
public delegate void GameViewDraw(GameViewUi ui, World world);
```

**Parameters**

- `ui`: What it is drawn with.
- `world`: The editor's world, to read as it draws.
