# WindowSetup

Record in `Abyss.Core`, from `Abyss.Core`.

The engine's window.

```csharp
public record WindowSetup
```

## Remarks

A window hands the frame loop to the system: afterward only `RunFrameLoop` advances the app, since [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe) does not pump the window's messages and it would stop responding. Create a world with a window, and run the loop, on the main thread, as the system's event loop requires; anywhere else is a native panic, reported as `AbyssStatus.Panic` with the reason. That is why no unit test opens a window.

## Constructors

### WindowSetup

```csharp
public WindowSetup(string Title = "AbyssEngine", int Width = 1280, int Height = 720)
```

The engine's window.

**Parameters**

- `Title`: Text in the title bar.
- `Width`: Width in logical pixels.
- `Height`: Height in logical pixels.

A window hands the frame loop to the system: afterward only `RunFrameLoop` advances the app, since [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe) does not pump the window's messages and it would stop responding. Create a world with a window, and run the loop, on the main thread, as the system's event loop requires; anywhere else is a native panic, reported as `AbyssStatus.Panic` with the reason. That is why no unit test opens a window.

## Properties

### Title

```csharp
public string Title { get; init; }
```

Text in the title bar.

### Width

```csharp
public int Width { get; init; }
```

Width in logical pixels.

### Height

```csharp
public int Height { get; init; }
```

Height in logical pixels.

### VSync

```csharp
public bool VSync { get; init; }
```

Whether to wait for vertical blank when presenting. On unless turned off.

### Embedded

```csharp
public bool Embedded { get; init; }
```

Whether this window is going to be docked inside another application's. Turns off decorations, starts it hidden, and lets the engine's event loop run off the main thread so the host can keep it - see [`World.WindowHandle`](abyss.core.world.md#windowhandle) for the other half.

**Windows and Linux only:** on macOS neither the engine nor a host toolkit can give up the main thread, so the flag is ignored and the window opens as its own.

### Fullscreen

```csharp
public FullscreenMode Fullscreen { get; init; }
```

How the window fills the screen: a window of the size given, or borderless across the screen it opens on.

### Resizable

```csharp
public bool Resizable { get; init; }
```

Whether the window can be resized. On unless turned off.

### Place

```csharp
public (int X, int Y)? Place { get; init; }
```

Where the window's client area's top left corner goes on the desktop, in physical pixels - where it was when it was last open, say - or null for where the platform puts a new window. A place on no monitor any more is not kept: the window opens in the middle of the primary one.

### Maximized

```csharp
public bool Maximized { get; init; }
```

Whether the window opens maximized: at [`WindowSetup.Place`](abyss.core.windowsetup.md#place) first, so that it goes back there when it is restored.
