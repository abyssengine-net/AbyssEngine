# SimulatedGamepad

Class in `Abyss.Core`, from `Abyss.Core`.

A gamepad that is not there, for a test of a game's input: what it is written as pressing is read on the next frame.

```csharp
public sealed class SimulatedGamepad
```

## Properties

### Entity

```csharp
public ulong Entity { get; }
```

The entity the engine keeps it as.

## Methods

### Press

```csharp
public void Press(GamepadButton button, float value = 1)
```

Writes `button` at `value`, zero to one: one for pressed, between for a trigger part way.

**Parameters**

- `button`
- `value`

### Release

```csharp
public void Release(GamepadButton button)
```

Writes `button` let go.

**Parameters**

- `button`

### Move

```csharp
public void Move(GamepadAxis axis, float value)
```

Writes `axis` at `value`, negative one to one.

**Parameters**

- `axis`
- `value`

### Disconnect

```csharp
public void Disconnect()
```

Unplugs it.
