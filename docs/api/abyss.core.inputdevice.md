# InputDevice

Record struct in `Abyss.Core`, from `Abyss.Core`.

The device a player last used.

```csharp
public readonly record struct InputDevice
```

## Constructors

### InputDevice

```csharp
public InputDevice(InputDeviceKind Kind, ushort Vendor)
```

The device a player last used.

**Parameters**

- `Kind`: The keyboard and mouse, or a gamepad.
- `Vendor`: A gamepad's maker's number, as USB numbers them; zero for the keyboard, or a pad that does not say.

## Properties

### Kind

```csharp
public InputDeviceKind Kind { get; init; }
```

The keyboard and mouse, or a gamepad.

### Vendor

```csharp
public ushort Vendor { get; init; }
```

A gamepad's maker's number, as USB numbers them; zero for the keyboard, or a pad that does not say.

### Gamepad

```csharp
public GamepadKind Gamepad { get; }
```

Whose gamepad it is, by its maker's number; [`GamepadKind.Other`](abyss.core.gamepadkind.md) for the keyboard and mouse.
