# Input actions

Input actions let your game ask whether the player pressed Jump, instead of checking for Space or a gamepad button. You group actions in maps, bind them to inputs, and read them in code.

## Actions, maps and bindings

An **action** is something a player does, such as Move or Jump. A **Button** action reads 0 to 1 and is held past halfway. An **Axis** reads −1 to 1. A **Vector2** reads two numbers, with up positive.

A **binding** is one input that drives an action. A **composite** binds several buttons: **Negative** and **Positive** for an axis, or **Up**, **Down**, **Left** and **Right** for a vector. When several bindings are in use, the strongest wins, so W A S D and a stick can both drive Move.

| Property | Description |
| --- | --- |
| **Dead Zone** | How far the input must move before it reads anything. Sticks default to 0.2, everything else to 0. |
| **Scale** | Multiplies the value. |
| **Invert** | Flips the value. A vector has **Invert X** and **Invert Y**. |

A **map** is a group of actions you turn on or off together, such as the game's controls or a menu's. Each map has a **Priority** and an **On at Start** setting.

### The default actions

A game without `settings/input.json` has a **Player** map, which is on, and a **UI** map for menus, which is off and has priority 10 (see [Keys and a gamepad](../ui/documents.md#keys-and-a-gamepad)).

| Action | Bindings |
| --- | --- |
| **Player/Move** | W A S D, the arrow keys, the left stick |
| **Player/Look** | Mouse motion, the right stick |
| **Player/Jump**, **Player/Interact** | Space or South, and E or West |
| **UI/Navigate** | The arrow keys, the left stick (dead zone 0.5), the D-pad |
| **UI/Submit**, **UI/Cancel** | Enter or South, and Escape or East |
| **UI/Point**, **UI/Click**, **UI/Scroll** | The mouse position, its left button and its wheel |

Jump, Interact, Submit, Cancel and Click are buttons, and the others are vectors. Gamepad buttons are named by position, so South is A on an Xbox pad (see [Gamepads](devices.md#gamepads)). Mouse motion is in pixels per frame, so give the mouse binding a **Scale** to make Look feel like a stick. The wheel is in lines, and a trackpad's scrolling is counted in lines too, so a Scroll binding moves about as far on either.

## The Input page

1. Open **Edit ▸ Project Settings… ▸ Input**.
2. Select a map in **Maps**, then an action or binding in **Actions of**. **+** adds a map or an action, and **+ Binding** adds a binding or a composite.
3. Change it under **Properties**. To set what a binding reads, click its **Path** and choose an input, or choose **Listen** and press it.

**Listen** doesn't hear the left and right mouse buttons, so choose them from **Mouse**. Changes reach a playing game right away.

## settings/input.json

The Input page saves your actions in this file, and you can also edit it by hand. A binding has one of `key`, `mouse`, `button`, `axis`, `stick` or `composite`, such as `{ "key": "Space" }`. It can also have `deadzone`, `scale` and `invert`, or `invertX` and `invertY`. Each entry has an `id` that stays the same when you rename it. Leave out the `id` when you add an entry by hand, and the editor adds one.

If the file can't be read, the game uses the default actions and the log says why.

## Read actions in code

Use `context.Input` in a system, or `world.Input` elsewhere.

```csharp
PlayerInput input = context.Input;

Vector2 move = input.Vector(Actions.Player.Move);   // up is +Y
if (input.Pressed(Actions.Player.Jump)) { /* ... */ }
if (input.HeldFor("Interact", 0.5f)) { /* ... */ }  // once, on the frame the hold gets there
```

The build generates `Actions` from `settings/input.json`, with a field for each action, so a mistyped name is a compile error. You can also name an action by its path, such as `"Player/Jump"`, or `"Jump"` if only one map has it.

| Member | Description |
| --- | --- |
| `Pressed`, `Released` | True on the frame it went down, or came up. |
| `Held` | True while held, or while an axis or vector is off zero. |
| `Value`, `Vector` | A button's or axis's value, or a vector's. |
| `HeldTime` | Seconds held, in game time. |
| `HeldFor(action, seconds)` | True on the frame a hold reaches `seconds`. |
| `Tapped(action, within)` | True on release after a hold of `within` seconds or less, 0.2 by default. |
| `Pointer` | The mouse position over the game, in logical pixels from the top left, or null. Only player 0 has one. |
| `State(action)` | All of these at once. Its `IsAmount` is true when the value is how far the mouse moved, not a position such as a stick's, so turn a view by the value itself, and by a stick's times `DeltaTime`. |

Pass `Pointer` to a camera's `ScreenRay` (see [What is under the pointer](../graphics/cameras.md#what-is-under-the-pointer)). Naming an action that doesn't exist throws, and so does a name two maps share.

### In a fixed system

A frame can run no fixed step or several, so a [fixed system](../concepts/ecs.md#systems-at-a-fixed-rate) reads what happened since the step before, not this frame. A press made in a frame with no step is seen by the next step, and only by that step. So `Pressed`, `Released`, `HeldFor` and `Tapped` work the same in a fixed system as in a frame system, and `Held`, `Value` and `Vector` read the input as it is now. A value from the mouse's motion or wheel is how far it moved since the step before, so a fixed system that turns with `Look` gets every bit of it.

### Maps and their priority

`input.Enable(map)` and `input.Disable(map)` turn a map on and off from the next frame, such as `input.Enable(Actions.Maps.UI)`. A map that's off reads zero. When two maps that are on bind the same key, the one with higher priority gets it. A button held when its map turns on is ignored until it's released. While a [text field](../ui/documents.md#ui-text-field) has focus, only the UI map reads the keyboard.

### Players

Player 0 reads every keyboard, mouse and gamepad. `world.InputOf(1)`, up to 7, gives another player with its own maps. You can't assign devices to these players yet.

## Actions made in code

`world.InputActions` returns a copy of the actions in use. Change it, then pass it to `world.UseInputActions`:

```csharp
InputActions actions = world.InputActions;
InputMap debug = actions.AddMap("Debug", priority: 0, enabled: true);
debug.Add("Dash", ActionType.Button, Bind.Key(Key.ShiftLeft), Bind.Button(GamepadButton.East));
world.UseInputActions(actions);
```

Name these actions by path, such as `"Debug/Dash"`. `UseInputActions` resets every player from the next frame. `ChangeInputActions` changes the actions while players keep their maps, held inputs and own bindings.

## Rebinding

Players can bind actions to their own inputs, which the engine saves in the [player's folder](../scripting/preferences.md). In a settings menu, `flow.Rebind` waits for the player's next input and binds it:

```csharp
schedule.AddFlow("Rebind Jump", async flow =>
{
    RebindResult? done = await flow.Rebind(flow.World.Input, Actions.Player.Jump);   // null if Escape or Start
    if (done is { Clashes.Count: > 0 })
    {
        // Tell them another action has that key too.
    }
});
```

It rebinds the first binding unless you pass `binding: 1`, or `part: "up"` for a part of a composite. It listens only on the device the binding uses, unless you pass `RebindOptions`. `input.ResetBindings()` puts back the game's bindings.

## Prompts

`input.Prompt(action)` returns what to press on the device the player used last, such as `Space`, `W/A/S/D` or `Cross`. `input.DeviceChanged` is true on the frame that device changes:

```csharp
if (input.DeviceChanged)
{
    Hint.Text = $"Press {input.Prompt(Actions.Player.Jump)} to jump";
}
```

## In the editor

The game reads the keyboard and mouse only while the Game panel has focus. Click in the panel to focus it again. Gamepads work whatever has focus. **Forget Players' Bindings** on the Input page clears the bindings players made in the editor.

## In the Scripting API

- [PlayerInput](../../api/abyss.core.playerinput.md): a player's actions, read, rebound and prompted.
- [InputActions](../../api/abyss.core.inputactions.md), [InputMap](../../api/abyss.core.inputmap.md) and [Bind](../../api/abyss.core.bind.md): actions made in code.
- [RebindResult](../../api/abyss.core.rebindresult.md) and [RebindOptions](../../api/abyss.core.rebindoptions.md): a player's own binding.
- [InputDevice](../../api/abyss.core.inputdevice.md) and [InputNames](../../api/abyss.core.inputnames.md): the device used last, and the names of keys and buttons.

## See also

- [Keyboard, mouse, touch and gamepads](devices.md)
- [Player preferences](../scripting/preferences.md)
- [The Game view](../editor/game-view.md)
