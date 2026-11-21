# Input actions

Input actions let your game ask whether the player pressed Jump, instead of checking for Space or a gamepad button. You group actions in maps, bind them to inputs, and read them in code.

## Actions, maps and bindings

An **action** is something a player does, such as Move or Jump. Each action has a type:

| Type | Value | Bound to, for example |
| --- | --- | --- |
| **Button** | 0 to 1. Held past halfway. | A key, a mouse button, a gamepad button or trigger |
| **Axis** | −1 to 1 | One direction of a stick, or two keys |
| **Vector2** | Two numbers, with up positive | A stick, four keys, or mouse motion |

A **binding** is one input that drives an action, such as a key, a mouse button, mouse motion or a stick. A **composite** binds several buttons: **Negative** and **Positive** for an axis, or **Up**, **Down**, **Left** and **Right** for a vector. When several bindings are in use, the strongest wins, so W A S D and a stick can both drive Move.

| Property | Description |
| --- | --- |
| **Dead Zone** | How far the input must move before it reads anything. Sticks default to 0.2, everything else to 0. |
| **Scale** | Multiplies the value. |
| **Invert** | Flips the value. A vector has **Invert X** and **Invert Y**. |

A **map** is a group of actions you turn on or off together, such as the game's controls or a menu's. Each map has a **Priority** and an **On at Start** setting.

### The default actions

A game without `settings/input.json` has these maps:

| Map | Action | Type | Bindings |
| --- | --- | --- | --- |
| **Player**, on | **Move** | Vector2 | W A S D, the arrow keys, the left stick |
| | **Look** | Vector2 | Mouse motion, the right stick |
| | **Jump** | Button | Space, South |
| | **Interact** | Button | E, West |
| **UI**, off, priority 10 | **Navigate** | Vector2 | The arrow keys, the left stick (dead zone 0.5), the D-pad |
| | **Submit** | Button | Enter, South |
| | **Cancel** | Button | Escape, East |
| | **Point** | Vector2 | The mouse position |
| | **Click** | Button | The left mouse button |
| | **Scroll** | Vector2 | The mouse wheel |

The UI map drives your game's menus. See [Keys and a gamepad](../ui/documents.md#keys-and-a-gamepad). Gamepad buttons are named by position, so South is A on an Xbox pad and Cross on a PlayStation pad. See [Gamepads](devices.md#gamepads).

Mouse motion is in pixels per frame, while a stick reads −1 to 1. To make Look feel the same on both, give the mouse binding a **Scale**, or check [the device used last](#prompts).

## The Input page

Open **Edit ▸ Project Settings… ▸ Input** to edit your actions. Select a map in **Maps**, then an action or binding in **Actions of**, and change it under **Properties**. **+** adds a map or an action, and **+ Binding** adds a binding or a composite.

To set what a binding reads:

1. Click its **Path**.
2. Choose an input from **Keyboard**, **Mouse** or **Gamepad**, or choose **Listen**.
3. If you chose **Listen**, press the key or button, or push the stick. Click the path to stop listening.

**Listen** doesn't hear the left and right mouse buttons, so choose them from **Mouse**. A new binding starts listening right away.

Drag rows to reorder them. Right-click a row for **Duplicate** and **Delete**. If you change an action's type, bindings that don't fit are removed, and Ctrl+Z brings them back.

Changes are saved to `settings/input.json` right away and reach a playing game. The page also shows the code for the selected action, such as `input.Pressed(Actions.Player.Jump)`.

**Forget Players' Bindings** clears the bindings players made while you played in the editor. See [Rebinding](#rebinding).

## settings/input.json

The Input page writes this file, and you can also edit it by hand. Each entry has an `id` that stays the same when you rename or move it. When you add an entry by hand, leave out the `id`, and the editor adds one.

```json
{
  "abyssInput": 1,
  "maps": [
    {
      "id": "122fb0bdbee384bd",
      "name": "Player",
      "priority": 0,
      "enabled": true,
      "actions": [
        {
          "id": "3219e890154b9e3f",
          "name": "Move",
          "type": "Vector2",
          "bindings": [
            {
              "id": "cb15d39d0a6ebb53",
              "composite": {
                "up": { "key": "W" },
                "down": { "key": "S" },
                "left": { "key": "A" },
                "right": { "key": "D" }
              }
            },
            { "id": "8f0cb683886829da", "stick": "Left", "deadzone": 0.2 }
          ]
        },
        {
          "id": "f903b5715b13271c",
          "name": "Jump",
          "type": "Button",
          "bindings": [
            { "id": "bc867645c8803632", "key": "Space" },
            { "id": "5b1e0c27d64aa9f2", "button": "South" }
          ]
        }
      ]
    }
  ]
}
```

A binding has one of `key`, `mouse`, `button`, `axis`, `stick` or `composite`. It can also have `deadzone`, `scale` and `invert`, or `invertX` and `invertY`. Names match their enums, such as `ArrowUp`, `ShiftLeft`, `South`, `LeftStickX` and `Motion`. If the file can't be read, the game uses the default actions and the log says why. Builds include the file.

## Read actions in code

Use `context.Input` in a system, or `world.Input` elsewhere.

```csharp
PlayerInput input = context.Input;

Vector2 move = input.Vector(Actions.Player.Move);   // up is +Y
if (input.Pressed(Actions.Player.Jump)) { /* ... */ }
if (input.HeldFor("Interact", 0.5f)) { /* ... */ }  // once, on the frame the hold gets there
input.Enable(Actions.Maps.UI);                      // from the next frame
```

The build generates `Actions` from `settings/input.json`, with a class for each map and a field for each action. `Actions.Maps` has a field for each map. A mistyped name is a compile error. You can also name an action by its path, such as `"Player/Jump"`, or `"Jump"` if only one map has it. Spaces are dropped in code, so `New Action` is `NewAction`.

| Member | Description |
| --- | --- |
| `Pressed(action)` | True on the frame it went down. |
| `Held(action)` | True while held, or while an axis or vector is off zero. |
| `Released(action)` | True on the frame it came up. |
| `Value(action)` | A button's or axis's value, or a vector's x. |
| `Vector(action)` | A vector's value. |
| `HeldTime(action)` | Seconds held, in game time. On the frame it's released, the total. |
| `HeldFor(action, seconds)` | True on the frame a hold reaches `seconds`. |
| `Tapped(action, within)` | True on release after a hold of `within` seconds or less. The default is 0.2. |
| `State(action)` | All of these at once. |
| `Pointer` | The mouse position over the game, in logical pixels from the top left, or null. Only player 0 has one. |

Pass `Pointer` to a camera's `ScreenRay` or `ScreenToWorld`. See [What is under the pointer](../graphics/cameras.md#what-is-under-the-pointer).

Naming an action that doesn't exist throws, and so does a name two maps share. You can't use `context.Input` inside `ForEachChunkParallel`.

### Maps and their priority

`input.Enable(map)`, `input.Disable(map)` and `input.IsEnabled(map)` turn maps on and off from the next frame. A map that's off reads zero, and its held actions are released.

When two maps that are on bind the same key, the map with higher priority gets it. So a menu's Cancel on Escape stops the game's Pause on Escape. Maps with the same priority share keys. A composite loses only the keys that are taken, so a menu that takes the arrow keys leaves W A S D working.

A button held when its map turns on is ignored until it's released. So the E that opens an inventory doesn't also press the menu's Close on E. Axes and sticks read right away.

### Players

Player 0 reads every keyboard, mouse and gamepad. `world.InputOf(1)` or `context.InputOf(1)`, up to 7, gives another player with its own maps. You can't assign devices to these players yet.

## Actions made in code

`world.InputActions` returns a copy of the actions in use. Change it, then pass it to `world.UseInputActions`:

```csharp
InputActions actions = world.InputActions;
if (actions.Map("Debug") is null)
{
    InputMap debug = actions.AddMap("Debug", priority: 0, enabled: true);
    debug.Add("Dash", ActionType.Button, Bind.Key(Key.ShiftLeft), Bind.Button(GamepadButton.East));
    debug.Add("Steer", ActionType.Axis, Bind.Keys(Key.A, Key.D), Bind.Axis(GamepadAxis.LeftStickX));
    debug.Add("Aim", ActionType.Vector2, Bind.Stick(GamepadStick.Right) with { Deadzone = 0.3f });
    world.UseInputActions(actions);
}

if (world.Input.Pressed("Debug/Dash")) { /* ... */ }
```

`Bind.Key`, `Bind.Mouse`, `Bind.Button`, `Bind.Axis` and `Bind.Stick` read one input. `Bind.Keys` makes a composite of two or four keys, and `Bind.Composite` makes one of any buttons. Use `with` to set `Deadzone`, `Scale`, `InvertX` and `InvertY`.

`UseInputActions` resets every player from the next frame. `ChangeInputActions` changes the actions while the game plays, and players keep their maps, held inputs and own bindings. Actions made in code have no field in `Actions`, so name them by path.

`InputActions.Default()` returns the default actions, and `InputActions.Read(folder)` reads a game's actions from its folder.

## Rebinding

Players can bind actions to their own inputs. The engine saves these in the player's folder and loads them at start. See [Player preferences](../scripting/preferences.md).

In a settings menu, `flow.Rebind` waits for the player's next input and binds it:

```csharp
schedule.AddFlow("Rebind Jump", async flow =>
{
    PlayerInput input = flow.World.Input;
    RebindResult? done = await flow.Rebind(input, Actions.Player.Jump);   // null if Escape or Start
    if (done is { Clashes.Count: > 0 })
    {
        // Tell them another action has that key too.
    }
});
```

It rebinds the first binding unless you pass `binding: 1`, or `part: "up"` for a part of a composite. It listens only on the device the binding uses. Escape or a gamepad's Start cancels. To change this, use `RebindOptions`. `Cancel` sets what cancels, `AnyDevice` accepts any device, and `Mouse` sets which mouse buttons count.

`Clashes` lists other actions in the map that use the same input. The binding is made anyway, so your game can tell the player.

To rebind without listening:

```csharp
input.Rebind(Actions.Player.Move, 0, BindingSource.Of(Key.I), part: "up");
BindingSource now = input.SourceOf(Actions.Player.Jump);   // the player's, or the game's
bool own = input.IsRebound(Actions.Player.Jump);
input.ResetBinding(Actions.Player.Jump);                   // back to the game's
input.ResetBindings();                                     // all back to the game's
```

`input.Rebindings` lists the player's bindings, and `input.ClashesOf(action, source)` lists the actions a source would clash with. If you change the game's actions, player bindings that no longer fit are dropped.

## Prompts

`input.Prompt(action)` returns what to press on the device the player used last, such as `Space`, `W/A/S/D`, `A` or `Cross`. It includes the player's own bindings.

```csharp
if (input.DeviceChanged)
{
    Hint.Text = $"Press {input.Prompt(Actions.Player.Jump)} to jump";
}
```

`input.LastDevice` is the keyboard and mouse or a gamepad. For a gamepad, `Gamepad` is `Xbox`, `PlayStation`, `Nintendo` or `Other`. `input.DeviceChanged` is true on the frame it changes. Prompts are text. To show button images, pick them from `LastDevice` and the binding. `InputNames` gives the same names for your own menus.

## In the editor

In the editor, the game reads the keyboard and mouse only while the Game panel has focus. Play gives it focus, and you can click in the panel to focus it again. While it has focus, the game gets the Scene view's keys. Gamepads work whatever has focus.

Bindings players make in the editor are saved in the project's `cache` folder, apart from a built game's. **Forget Players' Bindings** on the Input page clears them.

## In the Scripting API

- [PlayerInput](../../api/abyss.core.playerinput.md): a player's actions, read each frame, rebound and prompted.
- [InputActions](../../api/abyss.core.inputactions.md), [InputMap](../../api/abyss.core.inputmap.md) and [InputAction](../../api/abyss.core.inputaction.md): the actions in their maps.
- [InputBinding](../../api/abyss.core.inputbinding.md), [Bind](../../api/abyss.core.bind.md) and [BindingSource](../../api/abyss.core.bindingsource.md): what drives an action.
- [ActionName](../../api/abyss.core.actionname.md) and [MapName](../../api/abyss.core.mapname.md): an action and a map as code names them.
- [RebindResult](../../api/abyss.core.rebindresult.md) and [RebindOptions](../../api/abyss.core.rebindoptions.md): a player's own binding.
- [InputDevice](../../api/abyss.core.inputdevice.md) and [InputNames](../../api/abyss.core.inputnames.md): the device used last, and the names of keys and buttons.

## See also

- [Keyboard, mouse and gamepads](devices.md)
- [Player preferences](../scripting/preferences.md)
- [The Game view](../editor/game-view.md)
