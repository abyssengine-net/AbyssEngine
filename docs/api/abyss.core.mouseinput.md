# MouseInput

Enum in `Abyss.Core`, from `Abyss.Core`.

What of the mouse a binding reads.

```csharp
public enum MouseInput
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Left` | 0 | The left button. |
| `Right` | 1 | The right button. |
| `Middle` | 2 | The middle button, usually the wheel. |
| `Back` | 3 | The back button, where a mouse has one. |
| `Forward` | 4 | The forward button, where a mouse has one. |
| `Motion` | 5 | How far it moved this frame, up positive. |
| `Scroll` | 6 | How far its wheel turned this frame, in lines: a trackpad's pixels are counted as lines too. |
| `Position` | 7 | Where the cursor is in the window, in its pixels from the top left; zero outside it. |
