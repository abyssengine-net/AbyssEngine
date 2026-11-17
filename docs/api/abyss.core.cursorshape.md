# CursorShape

Enum in `Abyss.Core`, from `Abyss.Core`.

The shapes the pointer can take over a window. Mirrors `abyss_core::window::cursor_shape`.

```csharp
public enum CursorShape : uint
```

## Remarks

Dear ImGui's nine, under the names CSS and Bevy give them, rather than every shape a platform has.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Default` | 0 | The platform's ordinary arrow. |
| `Text` | 1 | Over text that can be typed into. |
| `Pointer` | 2 | Over something followed when clicked: a link. |
| `Move` | 3 | Moving something in any direction. |
| `NotAllowed` | 4 | Over something that will not take the click. |
| `ResizeEW` | 5 | On a vertical edge: the splitter between two side-by-side panels. |
| `ResizeNS` | 6 | On a horizontal edge. |
| `ResizeNESW` | 7 | On a corner that resizes along the rising diagonal. |
| `ResizeNWSE` | 8 | On a corner that resizes along the falling diagonal. |
