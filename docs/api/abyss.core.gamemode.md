# GameMode

Enum in `Abyss.Core`, from `Abyss.Core`.

Which of a game's systems run on a world's frames.

```csharp
public enum GameMode
```

## Remarks

Numbered as the native library numbers them. A system that runs always reads [`World.GameMode`](abyss.core.world.md#gamemode) to tell editing from playing.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Editing` | 0 | Open in an editor and not playing: only the plugins marked [`ExecuteAlwaysAttribute`](abyss.core.executealwaysattribute.md) run. |
| `Playing` | 1 | All of it runs. A game on its own is always playing. |
| `Paused` | 2 | None of it runs, what always runs included: a game held in Play mode. |
