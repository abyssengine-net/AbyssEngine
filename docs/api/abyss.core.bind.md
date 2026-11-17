# Bind

Class in `Abyss.Core`, from `Abyss.Core`.

Bindings made in code: `map.Add("Jump", ActionType.Button, Bind.Key(Key.Space), Bind.Button(GamepadButton.South))`.

```csharp
public static class Bind
```

## Remarks

Each is an [`InputBinding`](abyss.core.inputbinding.md), so `with` sets what is done to it: `Bind.Stick(GamepadStick.Left) with { Deadzone = 0.3f }`.

## Methods

### Key

```csharp
public static InputBinding Key(Key key)
```

A key.

**Parameters**

- `key`

### Mouse

```csharp
public static InputBinding Mouse(MouseInput input)
```

A mouse button, or the mouse's motion, wheel or position.

**Parameters**

- `input`

### Button

```csharp
public static InputBinding Button(GamepadButton button)
```

A gamepad's button.

**Parameters**

- `button`

### Axis

```csharp
public static InputBinding Axis(GamepadAxis axis)
```

One direction of a gamepad's stick.

**Parameters**

- `axis`

### Stick

```csharp
public static InputBinding Stick(GamepadStick stick)
```

A gamepad's stick.

**Parameters**

- `stick`

### Keys

```csharp
public static InputBinding Keys(Key negative, Key positive)
```

Two keys as an axis: the positive less the negative, `Bind.Keys(Key.A, Key.D)`.

**Parameters**

- `negative`
- `positive`

### Keys

```csharp
public static InputBinding Keys(Key up, Key down, Key left, Key right)
```

Four keys as a vector at most one long, `Bind.Keys(Key.W, Key.S, Key.A, Key.D)`.

**Parameters**

- `up`
- `down`
- `left`
- `right`

### Composite

```csharp
public static InputBinding Composite(BindingSource negative, BindingSource positive)
```

Two pressed things as an axis: the positive less the negative.

**Parameters**

- `negative`
- `positive`

### Composite

```csharp
public static InputBinding Composite(BindingSource up, BindingSource down, BindingSource left, BindingSource right)
```

Four pressed things as a vector at most one long.

**Parameters**

- `up`
- `down`
- `left`
- `right`
