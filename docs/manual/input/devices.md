# Keyboard, mouse, touch and gamepads

Most games read [input actions](actions.md), which work the same on every device. This page covers reading the keyboard, mouse, touch screen and gamepads directly, shaking gamepads, and simulating them in tests.

## Read keys and the mouse directly

`world.ReadInput()` returns an `InputState`, a snapshot of the keyboard and mouse for this frame.

```csharp
InputState input = world.ReadInput();

if (input.IsDown(Key.W)) { /* ... */ }
if (input.AllDown(Key.ControlLeft, Key.S)) { /* ... */ }
if (input.WasPressed(Key.Escape)) { /* ... */ }
```

| Member | Description |
| --- | --- |
| `IsDown(key)`, `WasPressed(key)`, `WasReleased(key)` | The key is down, went down this frame, or came up this frame. |
| `AllDown(keys)` | Every key in the combination is down. |
| `MouseHeld`, `MousePressed`, `MouseReleased` | The mouse buttons that are down, went down or came up, as `MouseButtons` flags. |
| `CursorInWindow`, `CursorX`, `CursorY` | Whether the cursor is in the window, and where, in logical pixels from the top left. |
| `MotionX`, `MotionY` | How far the mouse moved this frame. Y is positive down. |
| `ScrollX`, `ScrollY`, `ScrollUnit` | How far the wheel turned this frame, in lines or pixels. |
| `HasWindow` | Whether there's a window. Without one, every field is zero. |

In a fixed system, "this frame" means since the step before, as it does for [actions](actions.md#in-a-fixed-system).

While the game plays in the editor, these read what the Game view has, as input actions do: nothing while you work in the editor's panels, and the cursor over the game's picture, in the game's pixels. `ReadKeys` and `ReadText` are the same. A mouse wheel scrolls in lines and a trackpad in pixels, so check `ScrollUnit`, or bind an [input action](actions.md) to the mouse's Scroll, which counts both in lines. Media keys, international keys and F13 and up aren't reported.

### Keys in the order they went down

The snapshot doesn't say in what order keys changed during a frame. `world.ReadKeys()` returns every key that went down or up since the last call, in order, as a `KeyEvent` with its `Key` and whether it went `Down`. Held keys don't repeat.

```csharp
foreach (KeyEvent pressed in world.ReadKeys())
{
    if (pressed.Down && pressed.Key == Key.Enter) { /* ... */ }
}
```

### Typed text

`world.ReadText()` returns the text typed since the last call, as Unicode code points in order. It handles key repeat, dead keys and input methods. Enter, Tab and Backspace aren't included, so read them as keys. A [text field](../ui/documents.md#ui-text-field) in a UI document reads typing for you.

Japanese, Chinese and Korean are typed with the system's input method, which composes text before it types it. A text field in a UI document turns it on while it has focus. For a text field your own code draws, call `world.SetInputMethod(window, caret)` while it has focus, with the caret in the window's logical pixels, and `world.SetInputMethod(null)` when it loses focus. `world.CompositionOf(window)` returns what the method is composing, for you to show at the caret. Once the player confirms it, `ReadText` returns it.

### Files dropped on the window

`world.ReadFileDrops()` lists the files dragged over or dropped on the game window since the last call. Each `FileDrop` has a `Path` and a `Kind`: `Hovered`, `Dropped` or `Canceled`.

## Keys are places on the keyboard

A [Key](../../api/abyss.core.key.md) names a position on the keyboard, with its US name, such as `Digit0`, `ArrowLeft` or `ShiftLeft`. `Key.W` is where W is on a US keyboard, which is Z on a French keyboard. For text a player types, read [typed text](#typed-text).

## The cursor

`world.Cursor` locks and hides the cursor, such as for a mouse-look camera:

```csharp
world.Cursor.Lock();     // from the next frame; mouse motion still comes
world.Cursor.Hide();     // hidden over the game

world.Cursor.Unlock();
world.Cursor.Show();
```

A locked cursor stays inside the game's window, and only while that window is in front. Switch to another window and the cursor is free there; come back and it's locked again.

In the editor, Escape releases the cursor, and a click in the game locks it again. Each Play starts with the cursor unlocked and shown.

## Gamepads

Read gamepads through actions, bound on the [Input page](actions.md#the-input-page). Every connected gamepad drives player 0. Buttons are named by position:

| `GamepadButton` | Xbox | PlayStation | Nintendo |
| --- | --- | --- | --- |
| `South` | A | Cross | B |
| `East` | B | Circle | A |
| `West` | X | Square | Y |
| `North` | Y | Triangle | X |
| `LeftShoulder`, `RightShoulder` | LB, RB | L1, R1 | L, R |
| `LeftTrigger`, `RightTrigger` | LT, RT | L2, R2 | ZL, ZR |
| `Select`, `Start` | View, Menu | Create, Options | −, + |

There are also `LeftStickPress`, `RightStickPress` and `DPadUp` to `DPadRight`. Triggers are buttons from 0 to 1. `GamepadAxis` values, such as `LeftStickX`, read −1 to 1 with up and right positive, and a `GamepadStick` is `Left`, `Right` or `DPad`. `input.LastDevice.Gamepad` tells you the maker, and [`input.Prompt`](actions.md#prompts) names buttons as they're printed.

### Rumble

`input.Rumble(strong, weak, seconds)` shakes the gamepads, the strong motor's low rumble and the weak motor's quick buzz each from 0 to 1, for that many seconds of real time. It replaces whatever was shaking. Call it once for a hit, or every frame for as long as it lasts, such as while a car drives over gravel: the same strengths again only make it last longer. `input.StopRumble()` stops it.

```csharp
if (hit)
{
    context.Input.Rumble(0.8f, 0.3f, 0.25f);
}
```

Gamepads shake on Windows and Linux. On Linux the gamepad's device file must be writable, as it is for most desktop users. On macOS and the web nothing shakes, and phones read no gamepads. The rumble stops when the game ends, and in the editor when Play stops.

## Touch

On a touch screen, `input.Touches` lists each finger on the game's picture this frame, in the order they came down, including those that lifted this frame. Each `Touch` has its `Id`, the same from when it comes down until it lifts, its `Position` and `Start` in the same pixels as `input.Pointer`, its `Delta` this frame, and whether it was `Pressed` or `Released` this frame. `Canceled` means the system took it, as a phone does for a call.

```csharp
foreach (Touch touch in context.Input.Touches)
{
    if (touch.Pressed)
    {
        Spark(touch.Position);
    }
}
```

The first finger is also the mouse: it moves the pointer and holds the left mouse button. So the game's interface is tapped and dragged as it's clicked, with no touch code. A finger stays the game's until it lifts, even when dragged past the picture's edge. In a fixed step, `Touches` reads what the fingers did since the step before, as actions do. On the web, the page gives the game every finger on its canvas, so the browser doesn't zoom or scroll the page with them.

## In the editor

`ReadInput`, `ReadKeys` and `ReadText` read the keyboard whatever panel has focus, while actions read it only while the Game panel has focus (see [In the editor](actions.md#in-the-editor)). `Touches` reads a finger that came down on the Game panel's picture while the panel has focus.

## Testing input

In a test, you can simulate devices. The world reads them on the next frame, even without a window.

```csharp
world.SimulateKey(Key.Space, down: true);
world.SimulateMouseButton(MouseButtons.Left, down: true);
world.SimulateMouseMotion(12f, -4f);   // pixels, positive down
world.SimulateScroll(0f, 1f);          // lines

world.SimulateTouch(1, TouchPhase.Started, new Vector2(40f, 30f));

SimulatedGamepad pad = world.SimulateGamepad(vendor: 0x054C);   // a Sony pad
pad.Press(GamepadButton.South);
pad.Move(GamepadAxis.LeftStickX, 1f);
pad.Disconnect();
```

To press a UI element, see [Test a game's interface](../ui/binding.md#test-a-games-interface).

## In the Scripting API

- [World](../../api/abyss.core.world.md): `ReadInput`, `ReadKeys`, `ReadText`, `Cursor` and the `Simulate` methods.
- [InputState](../../api/abyss.core.inputstate.md), [Key](../../api/abyss.core.key.md) and [KeyEvent](../../api/abyss.core.keyevent.md): the keyboard and mouse this frame, and keys in order.
- [GameCursor](../../api/abyss.core.gamecursor.md): the locked and hidden cursor.
- [Touch](../../api/abyss.core.touch.md) and [TouchPhase](../../api/abyss.core.touchphase.md): a finger on a touch screen, and what a simulated one does.
- [PlayerInput](../../api/abyss.core.playerinput.md): `Touches`, `Rumble` and `StopRumble`.
- [GamepadButton](../../api/abyss.core.gamepadbutton.md) and [GamepadAxis](../../api/abyss.core.gamepadaxis.md): a gamepad's buttons and sticks.
- [SimulatedGamepad](../../api/abyss.core.simulatedgamepad.md): a simulated gamepad for tests.

## See also

- [Input actions](actions.md)
- [The Game view](../editor/game-view.md)
- [Test a game's interface](../ui/binding.md#test-a-games-interface)
