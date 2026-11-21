# Keyboard, mouse and gamepads

Most games read [input actions](actions.md), which work the same on every device. This page covers reading the keyboard, mouse and gamepads directly, and simulating them in tests.

## Read keys and the mouse directly

`world.ReadInput()` returns an `InputState`, a snapshot of the keyboard and mouse for this frame. Read it once per frame and query it as often as you like.

```csharp
InputState input = world.ReadInput();

if (input.IsDown(Key.W)) { /* ... */ }
if (input.AllDown(Key.ControlLeft, Key.S)) { /* ... */ }
if (input.WasPressed(Key.Escape)) { /* ... */ }

if (input.MousePressed.HasFlag(MouseButtons.Left) && world.Input.Pointer is Vector2 pointer)
{
    Pick(pointer);
}
```

| Member | Description |
| --- | --- |
| `IsDown(key)`, `WasPressed(key)`, `WasReleased(key)` | The key is down, went down this frame, or came up this frame. |
| `AllDown(keys)` | Every key in the combination is down. |
| `MouseHeld`, `MousePressed`, `MouseReleased` | The mouse buttons that are down, went down or came up, as `MouseButtons` flags: `Left`, `Right`, `Middle`, `Back` and `Forward`. |
| `CursorInWindow`, `CursorX`, `CursorY` | Whether the cursor is in the window, and where, in logical pixels from the top left. |
| `MotionX`, `MotionY` | How far the mouse moved this frame. |
| `ScrollX`, `ScrollY`, `ScrollUnit` | How far the wheel turned this frame, and in what unit. |
| `HasWindow` | Whether there's a window. Without one, every field is zero. |

To use the snapshot in a system, register your own `InputState` resource, copy the snapshot into it once per frame, and take it as `Res<InputState>`. See [Resources](../concepts/csharp.md#resources).

Keep these in mind:

- **The cursor position is the window's.** In the editor, that's the editor window. For the point over the game, read `world.Input.Pointer`. See [Read actions in code](actions.md#read-actions-in-code).
- **Mouse motion keeps coming while the cursor is locked** or at the screen's edge. Its Y is positive down, while an action's is positive up.
- **Scroll comes in lines or pixels.** A mouse wheel reports lines and a trackpad reports pixels. Check `ScrollUnit` and handle both.
- **Media keys, international keys and F13 and up aren't reported.**

### Keys in the order they went down

The snapshot shows which keys changed during a frame, but not their order. If a player types Ctrl+A and then a capital X quickly, the snapshot reads Ctrl+Shift+A. `world.ReadKeys()` returns every key that went down or up since the last call, in order. Each is a `KeyEvent` with its `Key` and whether it went `Down`.

```csharp
foreach (KeyEvent pressed in world.ReadKeys())
{
    if (pressed.Down && pressed.Key == Key.Enter) { /* ... */ }
}
```

Each event comes once, and held keys don't repeat. The result is valid until the next call, so copy what you keep.

### Typed text

`world.ReadText()` returns the text typed since the last call, as Unicode code points in order. It handles key repeat, dead keys and input methods. Read it once per frame.

Enter, Tab and Backspace aren't included, so read them as keys. Letters typed with Ctrl or Super held aren't included either. Ctrl+Alt, which is AltGr on many keyboards, does type text.

A [text field](../ui/documents.md#ui-text-field) in a UI document reads typing for you.

### Files dropped on the window

`world.ReadFileDrops()` lists the files dragged over or dropped on the game window since the last call. Each `FileDrop` has a `Path` and a `Kind`: `Hovered`, `Dropped` or `Canceled`.

## Keys are places on the keyboard

A `Key` names a position on the keyboard, after the US layout. `Key.W` is the key where W is on a US keyboard, which is Z on a French keyboard. So W A S D controls are in the same place on every layout. `Key.Semicolon` is the key right of L.

For text a player types, read [typed text](#typed-text) instead of keys. Prompts name keys by their US names, such as `W` or `Left Shift`.

| Keys | Names |
| --- | --- |
| Letters and digits | `A` to `Z`, `Digit0` to `Digit9` |
| Function keys | `F1` to `F12` |
| Arrows | `ArrowLeft`, `ArrowRight`, `ArrowUp`, `ArrowDown` |
| Modifiers | `ShiftLeft`, `ShiftRight`, `ControlLeft`, `ControlRight`, `AltLeft`, `AltRight`, `SuperLeft`, `SuperRight` |
| Editing | `Space`, `Enter`, `Escape`, `Tab`, `Backspace`, `Delete`, `Insert`, `Home`, `End`, `PageUp`, `PageDown` |
| Punctuation | `Minus`, `Equal`, `BracketLeft`, `BracketRight`, `Backslash`, `Semicolon`, `Quote`, `Comma`, `Period`, `Slash`, `Backquote` |
| Keypad | `Numpad0` to `Numpad9`, `NumpadAdd`, `NumpadSubtract`, `NumpadMultiply`, `NumpadDivide`, `NumpadDecimal`, `NumpadEnter` |
| Others | `CapsLock`, `NumLock`, `ScrollLock`, `PrintScreen`, `Pause` |

## The cursor

Use `world.Cursor` to lock and hide the cursor, such as for a mouse-look camera:

```csharp
world.Cursor.Lock();     // from the next frame; mouse motion still comes
world.Cursor.Hide();     // hidden over the game

world.Cursor.Unlock();
world.Cursor.Show();

bool held = world.Cursor.IsLocked;
```

A built game locks and hides the cursor in its window. In the editor, the cursor is locked in the Game panel while the panel has focus, and hidden over the game. Press Escape to release it, and click in the game to lock it again. Each Play starts with the cursor unlocked and shown.

## Gamepads

Read gamepads through actions. Bind an action to a gamepad's buttons or sticks on the [Input page](actions.md#the-input-page) or in code, then read the action. Every connected gamepad drives player 0. The engine reads gamepads through Bevy's `bevy_gilrs`.

Buttons are named by their position:

| `GamepadButton` | Xbox | PlayStation | Nintendo |
| --- | --- | --- | --- |
| `South` | A | Cross | B |
| `East` | B | Circle | A |
| `West` | X | Square | Y |
| `North` | Y | Triangle | X |
| `LeftShoulder`, `RightShoulder` | LB, RB | L1, R1 | L, R |
| `LeftTrigger`, `RightTrigger` | LT, RT | L2, R2 | ZL, ZR |
| `Select`, `Start` | View, Menu | Create, Options | −, + |
| `LeftStickPress`, `RightStickPress` | LS, RS | L3, R3 | Left Stick Press, Right Stick Press |
| `DPadUp`, `DPadDown`, `DPadLeft`, `DPadRight` | D-Pad Up, and so on | | |

Triggers are buttons from 0 to 1, held past halfway. Stick directions are `GamepadAxis` values, `LeftStickX`, `LeftStickY`, `RightStickX` and `RightStickY`, from −1 to 1 with up and right positive. A whole stick is a `GamepadStick`: `Left`, `Right` or `DPad`.

`input.LastDevice.Gamepad` tells you the gamepad's maker: `Xbox`, `PlayStation`, `Nintendo` or `Other`. `input.Prompt` names buttons as they're printed on it. See [Prompts](actions.md#prompts). Rumble and touch aren't supported yet.

## In the editor

In the editor, actions read the keyboard and mouse only while the Game panel has focus. Gamepads work whatever has focus. See [In the editor](actions.md#in-the-editor).

`ReadInput`, `ReadKeys` and `ReadText` read the keyboard whatever panel has focus, and give the cursor position in the editor window. To make your game behave the same in the editor as in a build, read actions.

## Testing input

In a test, you can simulate devices. The world reads them on the next frame.

```csharp
world.SimulateKey(Key.Space, down: true);
world.SimulateMouseButton(MouseButtons.Left, down: true);
world.SimulateMouseMotion(12f, -4f);   // pixels, positive down
world.SimulateScroll(0f, 1f);          // lines

SimulatedGamepad pad = world.SimulateGamepad(vendor: 0x054C);   // a Sony pad
pad.Press(GamepadButton.South);
pad.Press(GamepadButton.RightTrigger, 0.4f);                     // part way
pad.Move(GamepadAxis.LeftStickX, 1f);
pad.Release(GamepadButton.South);
pad.Disconnect();
```

These work in a world without a window too. To press a UI element, see [Test a game's interface](../ui/binding.md#test-a-games-interface).

## In the Scripting API

- [InputState](../../api/abyss.core.inputstate.md): the keyboard and mouse this frame.
- [Key](../../api/abyss.core.key.md), [MouseButtons](../../api/abyss.core.mousebuttons.md) and [ScrollUnit](../../api/abyss.core.scrollunit.md): what the snapshot names.
- [KeyEvent](../../api/abyss.core.keyevent.md) and [FileDrop](../../api/abyss.core.filedrop.md): keys in order, and dropped files.
- [GameCursor](../../api/abyss.core.gamecursor.md): the locked and hidden cursor.
- [GamepadButton](../../api/abyss.core.gamepadbutton.md), [GamepadAxis](../../api/abyss.core.gamepadaxis.md), [GamepadStick](../../api/abyss.core.gamepadstick.md) and [GamepadKind](../../api/abyss.core.gamepadkind.md): a gamepad's buttons, sticks and maker.
- [SimulatedGamepad](../../api/abyss.core.simulatedgamepad.md): a simulated gamepad for tests.
- [World](../../api/abyss.core.world.md): `ReadInput`, `ReadKeys`, `ReadText`, `Cursor` and the `Simulate` methods.

## See also

- [Input actions](actions.md)
- [The Game view](../editor/game-view.md)
- [Test a game's interface](../ui/binding.md#test-a-games-interface)
