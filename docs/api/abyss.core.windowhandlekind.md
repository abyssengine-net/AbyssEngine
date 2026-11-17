# WindowHandleKind

Enum in `Abyss.Core`, from `Abyss.Core`.

Which platform's window handle [`World.WindowHandle`](abyss.core.world.md#windowhandle) returned, without which the handle cannot be used.

```csharp
public enum WindowHandleKind : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Win32` | 1 | A Win32 `HWND`. |
| `Xlib` | 2 | An Xlib window id. |
| `Wayland` | 3 | A Wayland `wl_surface` pointer. |
| `AppKit` | 4 | An AppKit `NSView` pointer. |
