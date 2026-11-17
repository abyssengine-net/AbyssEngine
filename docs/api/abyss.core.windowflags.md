# WindowFlags

Enum in `Abyss.Core`, from `Abyss.Core`.

How a window beside the primary behaves. Mirrors `abyss_core::window::window_flags`.

```csharp
public enum WindowFlags : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | No frame, no taskbar button, not above everything, and no focus when it appears. |
| `FocusOnAppear` | 1 | Take the keyboard when it appears. A panel wants this; a tooltip does not. |
| `Taskbar` | 2 | Appear in the taskbar. Windows only; ignored elsewhere. |
| `Topmost` | 4 | Stay above every ordinary window. |
| `Decorated` | 8 | Have the platform's title bar and border. |
| `NoMinimize` | 16 | No minimize button in that title bar: a window that belongs to another, as a torn-off panel belongs to the editor's, is minimized with it rather than on its own. |
