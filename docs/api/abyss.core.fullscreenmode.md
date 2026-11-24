# FullscreenMode

Enum in `Abyss.Core`, from `Abyss.Core`.

How a built game's window fills the screen.

```csharp
public enum FullscreenMode
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Windowed` | 0 | A window, of the size Player says. |
| `Borderless` | 1 | A window without a border the size of the screen it is on, the desktop's resolution kept. |
| `Exclusive` | 2 | The screen the game's own, at the resolution [`GameDisplay.Resolution`](abyss.core.gamedisplay.md#resolution) says, or the desktop's. On a phone and in a browser, as [`FullscreenMode.Borderless`](abyss.core.fullscreenmode.md). |
