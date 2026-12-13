# PlayerInput

Class in `Abyss.Core`, from `Abyss.Core`.

One player's input actions, queried each frame: `context.Input.Pressed(Actions.Player.Jump)`, `context.Input.Vector("Move")`.

```csharp
public sealed class PlayerInput
```

## Remarks

A frame's first query reads every action's state in one call to the engine, and later queries answer from that, so querying is cheap from any system, including several at once. A fixed system reads what happened since the step before began, so a press is seen by exactly one step whether a frame runs none, one or several. Actions are named as [`ActionName`](abyss.core.actionname.md) describes. Player zero reads every keyboard, mouse and gamepad; later players read nothing until devices can be assigned to players. Each player has its own enabled maps and its own bindings ([`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind)).

## Properties

### Rebindings

```csharp
public IReadOnlyList<Rebinding> Rebindings { get; }
```

This player's own bindings, in place of the game's.

### Player

```csharp
public int Player { get; }
```

Which player it is, from zero.

### LastDevice

```csharp
public InputDevice LastDevice { get; }
```

The device this player last used, of what the game is given - a key or a mouse button pressed, the mouse moved further than it drifts, or a gamepad's button or stick pushed past halfway - and for a gamepad, whose: what [`PlayerInput.Prompt`](abyss.core.playerinput.md#prompt) names the buttons for.

### Pointer

```csharp
public Vector2? Pointer { get; }
```

Where the mouse cursor is over the game's picture this frame, in logical pixels from its top left: the point [`World.ScreenRay`](abyss.core.world.md#screenray) and [`World.ScreenToWorld`](abyss.core.world.md#screentoworld) take; in the editor, in the Game panel's picture. Null while the cursor is off the picture or the mouse is not the game's, and for a player after the first, who reads no mouse.

### DeviceChanged

```csharp
public bool DeviceChanged { get; }
```

Whether [`PlayerInput.LastDevice`](abyss.core.playerinput.md#lastdevice) changed this frame: the frame to show the other device's prompts.

## Methods

### Rebind

```csharp
public RebindResult Rebind(ActionName action, int binding, BindingSource source, string? part = null)
```

Binds the `binding`th binding of `action` (for a composite, its `part`) to `source` for this player, replacing the game's, from the next frame; saved in the player's folder, if the game has one, and restored at the next start.

**Parameters**

- `action`: The action.
- `binding`: Which of its bindings, from zero, in the order of [`InputAction.Bindings`](abyss.core.inputaction.md#bindings).
- `source`: What it reads now.
- `part`: For a composite, which part: `up`, `down`, `left` or `right`; `negative` or `positive`.

**Exceptions**

- `ArgumentException`: No action in use has that name, a composite's part is missing or invalid, or the source does not fit.
- `ArgumentOutOfRangeException`: The action has no binding `binding`.

It binds even when another action of the map uses the source too; the result names it, so the game can move that binding or tell the player. Rebinding to the game's own source restores the game's binding and keeps nothing of the player's for it. [`GameCode.Rebind`](abyss.core.gamecode.md#rebind) listens for the player's next press and binds it.

### SourceOf

```csharp
public BindingSource SourceOf(ActionName action, int binding = 0, string? part = null)
```

What the `binding`th binding of `action`, or the part `part` of it, reads for this player: theirs, or the game's.

**Parameters**

- `action`
- `binding`
- `part`

**Exceptions**

- `ArgumentException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).
- `ArgumentOutOfRangeException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).

### IsRebound

```csharp
public bool IsRebound(ActionName action, int binding = 0, string? part = null)
```

Whether this player has a binding of their own in place of that one.

**Parameters**

- `action`
- `binding`
- `part`

**Exceptions**

- `ArgumentException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).
- `ArgumentOutOfRangeException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).

### ResetBinding

```csharp
public bool ResetBinding(ActionName action, int binding = 0, string? part = null)
```

Puts the game's binding back in place of this player's own, or a composite's part.

**Parameters**

- `action`
- `binding`
- `part`

**Returns** Whether they had one there.

**Exceptions**

- `ArgumentException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).
- `ArgumentOutOfRangeException`: As [`PlayerInput.Rebind`](abyss.core.playerinput.md#rebind).

### ResetBindings

```csharp
public void ResetBindings()
```

Puts the game's bindings back in place of every one of this player's own.

### ClashesOf

```csharp
public IReadOnlyList<InputAction> ClashesOf(ActionName action, BindingSource source)
```

The other actions of `action`'s map this player has on `source`.

**Parameters**

- `action`
- `source`

**Exceptions**

- `ArgumentException`: No action in use is the one named.

### Prompt

```csharp
public string Prompt(ActionName action)
```

What to press for `action`, named for the device this player last used: `Space`, `A` on one maker's pad and `Cross` on another's, `W/A/S/D` for four keys - its first binding on that device, the player's own where they have one, or its first at all where none is; nothing for an action with no bindings.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named.

### State

```csharp
public InputActionState State(ActionName action)
```

The action's state this frame.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Pressed

```csharp
public bool Pressed(ActionName action)
```

Whether it went down this frame; in a fixed step, since the step before.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Held

```csharp
public bool Held(ActionName action)
```

Whether it is held.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Released

```csharp
public bool Released(ActionName action)
```

Whether it came up this frame; in a fixed step, since the step before.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Value

```csharp
public float Value(ActionName action)
```

Its value: a button's how far pressed, an axis's, a vector's x.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Vector

```csharp
public Vector2 Vector(ActionName action)
```

A vector's value, up positive.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### HeldTime

```csharp
public float HeldTime(ActionName action)
```

Seconds it has been held: zero the frame it is pressed and while it is not held, and on the frame it is let go, how long it was.

**Parameters**

- `action`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### HeldFor

```csharp
public bool HeldFor(ActionName action, float seconds)
```

Whether it has been held for `seconds` as of this frame and had not been the frame before: true on the one frame the hold gets there, so `if (input.HeldFor("Interact", 0.5f)) OpenDoor();` opens it once.

**Parameters**

- `action`
- `seconds`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Tapped

```csharp
public bool Tapped(ActionName action, float within = 0.2)
```

Whether it came up this frame after being held no longer than `within` seconds: a tap.

**Parameters**

- `action`
- `within`

**Exceptions**

- `ArgumentException`: No action in use is the one named, or more than one map has an action of the name its path says alone.

### Enable

```csharp
public void Enable(MapName map)
```

Switches the map on for this player from the next frame.

**Parameters**

- `map`

**Exceptions**

- `ArgumentException`: No map in use is the one named.

### Disable

```csharp
public void Disable(MapName map)
```

Switches the map off for this player from the next frame: its actions read zero, and one held comes up.

**Parameters**

- `map`

**Exceptions**

- `ArgumentException`: No map in use is the one named.

### IsEnabled

```csharp
public bool IsEnabled(MapName map)
```

Whether this player has the map on.

**Parameters**

- `map`

**Exceptions**

- `ArgumentException`: No map in use is the one named.
