# InputState

Struct in `Abyss.Core`, from `Abyss.Core`.

Everything the engine knows about the keyboard and mouse this frame.

```csharp
public struct InputState
```

## Remarks

One value, read once: Bevy's input is hash sets and resources that cannot cross a C ABI, and a crossing per `if (input.IsDown(Key.W))` is the per-item cost this engine avoids.

Get one with [`World.ReadInput`](abyss.core.world.md#readinput) at the top of the frame; all zero in a world with no window. For a system, copy it into a resource of your own once a frame and declare `Res<InputState>`.

## Properties

### MouseHeld

```csharp
public readonly MouseButtons MouseHeld { get; }
```

Mouse buttons currently down.

### MousePressed

```csharp
public readonly MouseButtons MousePressed { get; }
```

Mouse buttons that went down this frame; read in a fixed step, since the step before began.

### MouseReleased

```csharp
public readonly MouseButtons MouseReleased { get; }
```

Mouse buttons that came up this frame; read in a fixed step, since the step before began.

### HasWindow

```csharp
public readonly bool HasWindow { get; }
```

Whether a window exists. Without one there is no input and every field is zero.

### CursorInWindow

```csharp
public readonly bool CursorInWindow { get; }
```

Whether the cursor is inside the window, and therefore whether [`InputState.CursorX`](abyss.core.inputstate.md#cursorx) means anything.

### CursorX

```csharp
public readonly float CursorX { get; }
```

Cursor x in logical pixels from the window's top left.

### CursorY

```csharp
public readonly float CursorY { get; }
```

Cursor y in logical pixels from the window's top left.

### MotionX

```csharp
public readonly float MotionX { get; }
```

How far the mouse moved this frame, horizontally; read in a fixed step, since the step before began.

Not the same as the change in [`InputState.CursorX`](abyss.core.inputstate.md#cursorx): motion keeps accumulating when the cursor is locked or has run off the edge of the screen, which is what a first-person camera wants and what a cursor position cannot give it.

### MotionY

```csharp
public readonly float MotionY { get; }
```

How far the mouse moved this frame, vertically; read in a fixed step, since the step before began.

### ScrollX

```csharp
public readonly float ScrollX { get; }
```

Horizontal scroll this frame, in [`InputState.ScrollUnit`](abyss.core.inputstate.md#scrollunit)s; read in a fixed step, since the step before began.

### ScrollY

```csharp
public readonly float ScrollY { get; }
```

Vertical scroll this frame, in [`InputState.ScrollUnit`](abyss.core.inputstate.md#scrollunit)s; read in a fixed step, since the step before began.

### ScrollUnit

```csharp
public readonly ScrollUnit ScrollUnit { get; }
```

Whether the scroll deltas are lines or pixels; in a fixed step, pixels only when every turn since the step before was.

## Methods

### IsDown

```csharp
public readonly bool IsDown(Key key)
```

Whether a key is currently down.

**Parameters**

- `key`

### WasPressed

```csharp
public readonly bool WasPressed(Key key)
```

Whether a key went down this frame; read in a fixed step, since the step before began.

**Parameters**

- `key`

### WasReleased

```csharp
public readonly bool WasReleased(Key key)
```

Whether a key came up this frame; read in a fixed step, since the step before began.

**Parameters**

- `key`

### AllDown

```csharp
public readonly bool AllDown(params ReadOnlySpan<Key> keys)
```

Whether every key in the combination is down.

**Parameters**

- `keys`

The shape a shortcut wants: `input.AllDown(Key.ControlLeft, Key.S)`. An empty combination is trivially down, which is what makes it safe to build one from configuration.
