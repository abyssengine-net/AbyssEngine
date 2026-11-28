# RenderSetup

Record in `Abyss.Core`, from `Abyss.Core`.

The renderer.

```csharp
public record RenderSetup
```

## Properties

### ClearColor

```csharp
public (float R, float G, float B, float A)? ClearColor { get; init; }
```

Linear RGBA in 0..1 for the color the window is cleared to, or `null` for the engine's default.

### CameraMsaa

```csharp
public int? CameraMsaa { get; init; }
```

How many samples a 2D or 3D camera draws with where it says none of its own - 1 for no MSAA, 2, 4 or 8 - or null for Bevy's four. A camera with an MSAA of its own keeps it.

A built game on Android gives its Player's Android Anti-Aliasing, none unless the game says, as a phone's GPU pays for MSAA in every pass Bevy draws.

### Gpu

```csharp
public bool Gpu { get; init; }
```

Whether there is a GPU to draw on; on unless turned off. Without one the renderer is built as it is with one - Bevy's shader library loaded, what a game's shaders import - and draws nothing, so it needs no window: what a build on a computer with no GPU makes, to compile a game's shaders against.
