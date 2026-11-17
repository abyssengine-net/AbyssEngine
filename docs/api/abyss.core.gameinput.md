# GameInput

Record struct in `Abyss.Core`, from `Abyss.Core`.

What of the devices a game has; see [`World.SetGameInput`](abyss.core.world.md#setgameinput).

```csharp
public readonly record struct GameInput
```

## Constructors

### GameInput

```csharp
public GameInput(bool KeyboardMouse, bool Gamepads, bool PutsCursor = true, GamePictureArea? Picture = null)
```

What of the devices a game has; see [`World.SetGameInput`](abyss.core.world.md#setgameinput).

**Parameters**

- `KeyboardMouse`: Whether it reads the keyboard and the mouse; a key held as it is given them stays the editor's until it is let go.
- `Gamepads`: Whether it reads gamepads.
- `PutsCursor`: Whether the engine puts the game's [`World.Cursor`](abyss.core.world.md#cursor) on the primary window itself, as for a game on its own; the editor holds it itself.
- `Picture`: Where its picture is, which `Point` is measured in; null for the whole primary window.

## Properties

### KeyboardMouse

```csharp
public bool KeyboardMouse { get; init; }
```

Whether it reads the keyboard and the mouse; a key held as it is given them stays the editor's until it is let go.

### Gamepads

```csharp
public bool Gamepads { get; init; }
```

Whether it reads gamepads.

### PutsCursor

```csharp
public bool PutsCursor { get; init; }
```

Whether the engine puts the game's [`World.Cursor`](abyss.core.world.md#cursor) on the primary window itself, as for a game on its own; the editor holds it itself.

### Picture

```csharp
public GamePictureArea? Picture { get; init; }
```

Where its picture is, which `Point` is measured in; null for the whole primary window.
