# Touch

Struct in `Abyss.Core`, from `Abyss.Core`.

One finger on a touch screen, as [`PlayerInput.Touches`](abyss.core.playerinput.md#touches) reads it.

```csharp
public readonly struct Touch
```

## Remarks

Laid out as `abyss_core::input::touch::TouchReading` is, 40 bytes.

## Properties

### Id

```csharp
public ulong Id { get; }
```

The finger's number, the same from the frame it comes down until it lifts.

### Position

```csharp
public Vector2 Position { get; }
```

Where it is over the game's picture, in logical pixels from its top left, as [`PlayerInput.Pointer`](abyss.core.playerinput.md#pointer) is; beyond the picture's edges where it was dragged off them.

### Start

```csharp
public Vector2 Start { get; }
```

Where it came down.

### Delta

```csharp
public Vector2 Delta { get; }
```

How far it moved this frame; in a fixed step, since the step before.

### Pressed

```csharp
public bool Pressed { get; }
```

Whether it came down this frame; in a fixed step, since the step before.

### Released

```csharp
public bool Released { get; }
```

Whether it lifted this frame, its last in the list; in a fixed step, since the step before.

### Canceled

```csharp
public bool Canceled { get; }
```

Whether the system took it rather than it lifting, as a phone does for a call; [`Touch.Released`](abyss.core.touch.md#released) too.
