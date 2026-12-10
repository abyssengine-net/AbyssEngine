# UiEventKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What an element of a shown UI document did.

```csharp
public enum UiEventKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Clicked` | 1 | A button was pressed and let go of over itself, or pressed from the keyboard or a gamepad. |
| `Toggled` | 2 | A toggle was turned on, the value one, or off, zero. |
| `Changed` | 3 | A slider moved, to the value. |
| `ChangeEnded` | 4 | A slider was let go of, or stepped by a key, at the value. |
| `TextChanged` | 5 | A text field's text changed. |
| `Submitted` | 6 | A text field was submitted: the UI map's Submit while it had focus. |
| `Canceled` | 7 | A modal document heard the UI map's Cancel: the event is its top element's. |
| `Pressed` | 8 | A button was pressed down by the mouse's left button, before it is let go of anywhere: what a slot of an inventory picks a stack up on. A press from the keyboard or a gamepad is a click alone. |
| `Revealed` | 9 | A text's typewriter showed its last letter (`-abyss-text-reveal`). |
