# FileDropKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a file dragged in from the desktop is doing.

```csharp
public enum FileDropKind : uint
```

## Remarks

The engine's numbers: `abyss_core::input::FileDropKind`.

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Hovered` | 0 | Dragged over a window, and not yet let go of. |
| `Dropped` | 1 | Let go of over a window. |
| `Canceled` | 2 | Dragged away again, or given up, with nothing dropped. It names no file. |
