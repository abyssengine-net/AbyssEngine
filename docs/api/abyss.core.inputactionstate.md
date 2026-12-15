# InputActionState

Struct in `Abyss.Core`, from `Abyss.Core`.

One action of one player's this frame, as the engine works it out from every device.

```csharp
public readonly struct InputActionState
```

## Remarks

Read in a fixed step, what happened since the step before began: [`InputActionState.Pressed`](abyss.core.inputactionstate.md#pressed) and [`InputActionState.Released`](abyss.core.inputactionstate.md#released) are true for the one step after a press, however many frames come between steps or steps in a frame, and a value the mouse's motion or wheel gives is how far they went since then. Laid out as `abyss_core::input::actions::ActionState` is, which is checked at startup.

## Properties

### Value

```csharp
public float Value { get; }
```

Its value: how far a button is pressed, zero to one; an axis's, negative one to one; a vector's x.

### Vector

```csharp
public Vector2 Vector { get; }
```

A vector's value, up positive; for a button or an axis, its value and zero.

### Held

```csharp
public bool Held { get; }
```

Whether it is held: a button pressed past halfway, an axis or vector off zero.

### Pressed

```csharp
public bool Pressed { get; }
```

Whether it went from not held to held this frame; in a fixed step, since the step before.

### Released

```csharp
public bool Released { get; }
```

Whether it went from held to not held this frame; in a fixed step, since the step before.

### IsAmount

```csharp
public bool IsAmount { get; }
```

Whether its value is an amount, how far the mouse moved or its wheel turned this frame (in a fixed step, since the step before), not a position such as a stick's: a view turned by it turns by the amount, and by a stick's value times the frame's seconds.

### HeldFor

```csharp
public float HeldFor { get; }
```

Seconds since it was pressed, by the game's clock: zero the frame it is pressed, and on the frame it is let go, how long it was held.

### HeldBefore

```csharp
public float HeldBefore { get; }
```

What [`InputActionState.HeldFor`](abyss.core.inputactionstate.md#heldfor) was the frame before, in a fixed step the step before: zero where it was not held.
