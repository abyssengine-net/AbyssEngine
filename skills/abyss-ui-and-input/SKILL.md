---
name: abyss-ui-and-input
description: "Build in-game UI and handle player input in an AbyssEngine game (C# on Bevy). Use when creating or editing a .ui UI document or a .css style sheet or theme, writing the C# half of a document's generated class (element members, partial void handlers such as OnPlayClicked, OnShown, OnCancel), showing a document with a UI Document component or world.Ui.Open, making a modal pause menu, HUD or settings screen, binding sliders, toggles, text fields, dropdowns and lists to game data, making template instances, localizing UI text; or when adding input actions to settings/input.json, reading Actions.Player.Jump through PlayerInput, switching the UI map on for keyboard and gamepad menu navigation, reading the keyboard, mouse, gamepad or touch, locking the cursor, rebinding keys and showing button prompts. Keywords: AbyssEngine, UI, .ui, style sheet, CSS, bevy_flair, rich text, typewriter, text effects, button, slider, dropdown, binding, modal, input, action, keyboard, mouse, gamepad, touch, rebind, mouse look."
license: MIT OR Apache-2.0
---

# AbyssEngine UI and input

A game's interface is UI documents (`.ui` files in `assets/`) styled by CSS sheets that bevy_flair reads. The build writes half of a C# class for each document. Input is actions in maps, kept in `settings/input.json` and named in code as `Actions.<Map>.<Action>`. When a feature here is only named, read its manual page (listed at the end) before you use it.

## Files

| File | What it is |
| --- | --- |
| `assets/ui/pause-menu.ui` | The document: JSON in the scene format, with its elements as entities carrying Bevy UI components |
| `assets/ui/pause-menu.ui.abyss` | Its sidecar: `{ "version": 1, "guid": "<32 new hex digits>" }`. Without a sidecar, the class is written but never made (warning ABYSS025) until the editor opens the project and writes one |
| `assets/ui/pause-menu.css` | Its sheet, named in its top element's `UiStyleSheets` |
| `scripts/PauseMenuView.cs` | Your half of the class |
| `settings/ui.json` | The theme (a sheet beneath every document) and the reference resolution, 1920×1080 by default |
| `settings/input.json` | The actions. If the file is missing, the game has the default actions, and they are still named in code |

## A document, its sheet and its class

A minimal document, in the format the editor reads and writes. Keep only structure, names and `UiClasses` in the document, and put layout and look in the sheet:

```json
{
  "abyssScene": 1,
  "ui": { "class": "PauseMenuView" },
  "assets": [],
  "entities": [
    { "id": 70311257730561, "name": "Screen", "components": {
        "Node": {}, "UiClasses": "screen",
        "UiStyleSheets": { "sheets": [{ "css": "ui/pause-menu.css" }] } } },
    { "id": 70311257730562, "name": "Title", "parent": 0,
      "components": { "Text": "Paused", "UiClasses": "title" } },
    { "id": 70311257730563, "name": "Resume", "parent": 0,
      "components": { "Node": {}, "Button": {}, "UiFocusFirst": {}, "UiClasses": "button" } },
    { "id": 70311257730564, "name": "Resume Label", "parent": 2,
      "components": { "Text": "Resume", "UiClasses": "button-label" } }
  ]
}
```

```css
.screen { width: 100%; height: 100%; flex-direction: column; justify-content: center; align-items: center; row-gap: 24px; background-color: #10131bcc; }
.title { font-size: 64px; color: #f3efe6; }
.button { padding: 14px 40px; border-radius: 10px; background-color: #f2c14e; transition: background-color 0.15s; }
.button:hover { background-color: #ffd56e; }
.button:focus-visible { outline-width: 3px; outline-color: #6e92f5; outline-offset: 3px; }
.button-label { font-size: 32px; color: #1b1f2b; }
```

```csharp
namespace MyGame;   // the game's root namespace, where the build writes the other half

partial class PauseMenuView
{
    partial void OnShown() => Title.Text = "Paused";
    partial void OnResumeClicked() => World.Ui.Close(Owner);
    partial void OnCancel() => World.Ui.Close(Owner);   // Escape or East, heard only while modal
}
```

Rules for the document file:

- `parent` is the parent's index in `entities`, not its `id`. The first entity with no parent is the top element.
- `id` is a positive whole number, unique in the document (two the same give ABYSS033). The class finds each element by its id, so keep ids unchanged when you edit.
- `ui.class` names the class, which always ends in `View` (error ABYSS056 otherwise): `PauseMenuView`, never `PauseMenu`, so a UI class never takes the name of the settings or data it shows. Without `ui.class`, the file name does: `main-menu.ui` becomes `MainMenuView`. Two documents with one class name is error ABYSS024. A file that is not a document is warning ABYSS023, and no class is written for it.
- `UiClasses` holds the element's classes, separated by spaces: `"item locked"`.
- `UiNavigation` sets where keys and a gamepad go from an element, each direction naming an element of the same document by its `id`: `"UiNavigation": { "down": { "entity": 70311257730564 } }`. Leave a direction out to go to the element drawn that way. `"UiFocusFirst": {}` marks the element that gets focus first.
- Paths in `UiStyleSheets`, in a scene's `UiDocument` and in `settings/ui.json` start at the assets folder, with no leading slash: `ui/pause-menu.css`.
- A Toggle (`Checkbox`), Slider or Dropdown is several elements working together. Make them with the editor's UI menu, or copy their structure from the documents page.

## The generated class

- **Members**: each named element becomes a `UiElement` member, its name joined word by word: `Resume Label` becomes `ResumeLabel`. An element with no name gets no member. A name the class already has (`World`, `Root`, `Owner`, `Remove`, `IsShown`), or a repeated name, gets a number: `Root2`.
- **Handlers**, with `Play` standing for the member:

| Element (component) | Handlers |
| --- | --- |
| Button (`Button`) | `OnPlayClicked()`, `OnPlayPressed()` (the mouse button goes down) |
| Toggle (`Checkbox`) | `OnPlayToggled(bool on)` |
| Slider (`Slider`) | `OnPlayChanged(float value)` while dragged, `OnPlayChangeEnded(float value)` |
| Text field (`UiTextField`) | `OnPlayChanged()` (read `Play.Text`), `OnPlaySubmitted(string text)` |
| Dropdown (`UiDropdown`) | `OnPlayChanged(int index)` |
| Every document | `OnShown()`, `OnHidden()`, `OnCancel()` (only while modal and topmost) |

- Implement a handler exactly as it is declared: `partial void`, no access modifier, the same parameter types and the member's spelling. Anything else fails to compile: a wrong name or parameter type gives CS0759 (nothing declares that partial method), and an access modifier gives CS8799. Renaming an element in the document renames its handlers, so update the code to match.
- Declare your half as `partial class NameView`, with no access modifier, in any namespace inside the game's root (`RootNamespace`, by default the project's name), such as `MyGame.UI`: the generated half is written in the namespace your half is in. Outside the root, the build reports ABYSS027. Declaring the same class partial in two namespaces is error ABYSS055.
- Touch elements in `OnShown` or later. Before the document is shown, an element does not exist and setting it throws, and so does `World`.
- Handlers run between frames on the engine thread, so they can spawn, load and open documents. A value your code sets (`Checked`, `Value`, `Picked`) raises no handler. A system asks instead: `world.Ui.Find<PauseMenuView>()?.Resume.WasClicked`.
- A control inside a template instance is heard by the template's own class (`LevelButtonView.OnLevelClicked`), never by the outer document's class.

## Show documents, modal and the UI map

- In a scene: `"UiDocument": { "document": { "ui": "ui/pause-menu.ui", "guid": "<its sidecar guid>" }, "sort_order": 0, "modal": true }`.
- From code: `ulong shown = world.Ui.Open<PauseMenuView>(modal: true, sortOrder: 10);` then `world.Ui.Close(shown);`. The document appears from the next frame, when `OnShown` runs. A document can close itself with `World.Ui.Close(Owner)`.
- A modal document holds the game: the game's maps go off, the UI map goes on, focus stays inside the document, and Cancel calls `OnCancel`. While it is open, a Player-map action never fires. Close it from `OnCancel`, a button, or an action of the UI map.
- The mouse works every document. Keys and gamepads work a document only through the UI map, which is off at start: for a menu that is not modal, call `input.Enable(Actions.Maps.UI)`. Menus find the map by the name `UI` and its actions by `Navigate`, `Submit` and `Cancel`, so never rename them.

Opening a pause menu on an action of your own (`Pause` on Escape and Start, added to the Player map):

```csharp
using Abyss.Core;
using MyGame;

[assembly: AbyssPlugin<Pausing>]

namespace MyGame;

public sealed class Pausing : IPlugin
{
    public void Build(Schedule schedule) => schedule.AddFlow("Pause", async flow =>
    {
        while (true)
        {
            await flow.Until(() => flow.World.Input.Pressed(Actions.Player.Pause));
            flow.World.Ui.Open<PauseMenuView>(modal: true);
        }
    });
}
```

## Elements, binding and templates

- `Text`; `SetText($"Score: {score}")` for text that changes every frame, which makes no garbage; `AddClass`, `RemoveClass`, `ToggleClass("low", hp < 20)` and `HasClass`; `Checked`, `Value`, `Picked`, `SetOptions(words)`; `Focus()`; `SetImage(image, ImageRegion.At(x, y, w, h))`; `MoveTo(at)`, with `world.Ui.Pointer` giving the pointer in UI units; `ClearStyle(Fields.Node.Left)` gives a value set from code back to the sheets. No property shows, hides or disables an element: toggle a class and style it, `.hidden { display: none; }`.
- `Bind` keeps an element equal to game data, read between frames: `Volume.Bind(() => s.Volume, v => s.Volume = v)` (float: a slider), `int` (a dropdown's pick or a slider), `bool` (a toggle), `string` (a label or a text field). An element has one binding. Bind in `OnShown`. A label bound to a string makes a new string every frame, so use `SetText` for per-frame text. For settings saved between runs, bind to the fields of the object `World.Preferences.Use<T>()` returns.
- Rich text: tags in any text, from code, a document or a localized string, `"The <shake>pier</shake> is <wave speed=2>moving</wave>"`: `<b>`, `<i>`, `<u>`, `<s>`, `<size=24>` or `150%`, `<color=#ff6040>`, `<outline=#101018 width=3>` and `<glow=#ffc040 width=10>` (2px black and 8px white by default), effects `<wave>`, `<shake>`, `<rainbow>`, `<fade>`, `<bounce>`, `<pop>`, `<spin>` (`speed=`, `strength=`), and `<pause=0.4>` for the typewriter. `<i>` leans the letters itself where the font has no italic face. `Text` reads back as written, tags included. For text players type, set `-abyss-text-markup: plain` on it, or a name like `<size=500>Bob` is read as a tag. A whole element moves with `-abyss-text-effect: wave` (`-abyss-text-effect-speed`, `-abyss-text-effect-strength`). A whole element is outlined or glows with `-abyss-text-outline: 2px #101018` and `-abyss-text-glow: 12px #ffc040` (width and color; the glow starts past the outline; a glow can grow over a transition of `-abyss-text-glow-width`). The typewriter is `-abyss-text-reveal: 30` (letters a second); `WasTextRevealed` says the line is out, `TextRevealed` whether it all shows, `RevealText()` skips ahead.
- Text materials: a material running a Text shader (one that imports `abyss::text`) draws a text's letters when given in the element's Material, instead of its box. Its fragment takes a `TextVertexOutput` (`uv`, `color`, `point` from 0,0 to 1,1 on the letter, `size`, `index`); `glyph(in)` reads the letter, white with its coverage in alpha, and `globals.time` is the time. Effects and the typewriter still apply.
- Templates: `ItemCardView card = Cards.Add<ItemCardView>();`, `card.Remove()`, `Cards.Clear()`, `Cards.Items`. To keep one instance per item: `Cards.Bind(items, (ItemCardView card, Item item) => card.Show(item));`, where `Show` is a method of your `ItemCardView` half. A template placed in the editor becomes a member typed as its class (`LevelButtonView Level1`). Each instance has its own class and hears its own controls. The outer sheet places instances (`.cards > .card`), and a template's own sheet reaches nothing outside it.

## Style sheets

- Order, lowest first: the element's own values, the theme, the document's sheets in list order, then values set over a rule (`UiInline`) and an image, a place or where a tween left a value, set from code. What code set stays through `:hover`, classes and transitions until `element.ClearStyle(field)`: after a tween flashes a button, call `Buy.ClearStyle(Fields.BackgroundColor.Color)` so its hover color shows again.
- Selectors: `.class`, `#Name` (escape spaces: `#Main\ Menu`), `button`, `text`, `:root`, `.a .b`, `.a > .b`. States: `:hover`, `:active`, `:focus`, `:focus-visible`, `:checked`, `:disabled`. The engine adds the class `touch` to every document's top on a touch screen, `rtl` in a right-to-left language, and `open` to an open dropdown. For sides that follow the language, write `margin-inline-start` and the other logical properties.
- `transition: all` is not read, so list each property: `transition: opacity 0.2s, scale 0.25s`. `var(--x)` takes a name alone: a fallback, `var(--x, red)`, drops the whole property.
- `url(...)` is relative to the sheet's folder. Start it with `/` to begin at the assets folder: `url("/ui/panel.png")`. Fonts: `@font-face { font-family: "Round"; src: url("/fonts/Round.otf"); }`. Text is drawn in Roboto until a sheet names another font. A bitmap font (BMFont `.fnt` and its pages) needs the engine's Bitmap Fonts package; then name the `.fnt` itself in `src`. Its all-white letters take the text's `color`, colored ones (gamepad icons) keep their own. From code, `element.SetFont(Addresses.Fonts.Titans)` gives a text an addressable font (a `FontAddress`), over its sheets.
- `opacity: 0` can still be clicked. Pair it with `visibility: hidden`, which waits for its transition to end before it hides.
- A panel hidden until code adds a class, such as `open`, is hidden in the editor too. Give its element `"UiPreviewClasses": "open"` in the `.ui`: the editor shows the document with that class, and the game never has it.
- A turn is kept as an angle, so `rotate: 360deg` equals `0deg`: keyframes from `0deg` straight to `360deg` never move. Spin with a keyframe every quarter turn (`0%`, `25%` at `90deg`, and so on to `100%` at `360deg`) and `linear` timing.
- Frosted glass: `backdrop-filter: blur(16px) saturate(180%) brightness(80%)`, the tint being the element's own translucent `background-color`. Liquid glass: `backdrop-filter: liquid(20px) blur(1px)`, the rim's width; more `blur()` frosts it. Each function once, any order; `none` turns it off. It shows the scene and the UI under the element, as on the web; UI under it costs a copy of the area it covers, so for a cheap panel over the scene alone add `-abyss-backdrop-source: scene`. Player's **Glass Shows: Scene Only**, or `World.SetUiGlass(false)`, makes all glass scene-only. Tween it with `Fields.BackdropFilter.Blur` and `.Liquid`; a transition needs a starting value such as `blur(0px)`.

## Input actions

- The defaults: map **Player** (on): `Move` (Vector2), `Look` (Vector2), `Jump` and `Interact` (Button). Map **UI** (off, priority 10): `Navigate`, `Submit`, `Cancel`, `Point`, `Click`, `Scroll`.
- Read them through `PlayerInput`: `context.Input` in a system, `world.Input` or `flow.World.Input` elsewhere. `Pressed`, `Held`, `Released`, `Value`, `Vector` (up is +Y), `HeldTime`, `HeldFor(a, s)`, `Tapped(a)`, plus `Enable`, `Disable` and `IsEnabled` for maps. A map change takes effect from the next frame.
- In a fixed system (`[AbyssSystem(Fixed = true)]`, `schedule.Fixed`), `Pressed`, `Released`, `HeldFor` and `Tapped` mean since the step before, and `world.ReadInput()` reads keys the same way: each press is seen by exactly one step, however many steps a frame runs. A value from mouse motion or the wheel (`Look`) is summed since the step before. Read a jump straight in the fixed system that moves the character; don't carry it over from a frame system with `jump |= ...`.
- Use the generated names, `Actions.Player.Jump` and `Actions.Maps.UI`, so a typo is a compile error. Words are joined: `New Action` becomes `NewAction`. A string path (`"Player/Jump"`) compiles even when misspelled, and then throws as the game runs.
- When a map of higher priority is on, it claims its keys from lower maps. A button already held when its map comes on counts only after it is let go of and pressed again.

Hand-editing `settings/input.json` (an action added to the Player map's `actions`):

```json
{
  "id": "6d2f0c9a41b7e835",
  "name": "Pause",
  "type": "Button",
  "bindings": [
    { "id": "a93c5e0217d4b6f8", "key": "Escape" },
    { "id": "0f7b2d9c8e3a5146", "button": "Start" }
  ]
}
```

- The file starts `{ "abyssInput": 1, "maps": [ ... ] }`. Each map has a `name`, and `id`, `priority`, `enabled` and `actions`. A map, action or binding may give its own `id` of exactly 16 hex digits, unique in the file and not zero. Leave it out and the engine works one out of where the entry is, the same each time the file is read, which the editor writes in when it next saves the file. Composite parts take no id.
- `type` is `Button`, `Axis` or `Vector2`. A binding names one of `key`, `mouse`, `button`, `axis` or `stick`, or holds a `composite` of `up`/`down`/`left`/`right` (Vector2) or `negative`/`positive` (Axis). It may add `deadzone`, `scale`, and `invert` (or `invertX`/`invertY` for a Vector2). Mouse `Motion` is in pixels per frame while a stick reads −1 to 1, so give the mouse binding a `scale`.
- Write names as the enums spell them. `Key`: `Space`, `Digit1`, `ArrowUp`, `ShiftLeft`, `ControlLeft`. `MouseInput`: `Left`, `Right`, `Middle`, `Motion`, `Scroll`, `Position`. `GamepadButton`: `South`, `East`, `West`, `North`, `LeftShoulder`, `RightTrigger`, `Select`, `Start`, `DPadUp`. `GamepadAxis`: `LeftStickX`. `GamepadStick`: `Left`, `Right`, `DPad`.
- A file replaces the defaults entirely. When you create one, write every default action you still use, and the whole UI map. If the engine cannot read the file (an id malformed or repeated, an unknown name), the game runs with the defaults and logs why. If the build cannot read it, it warns ABYSS022 and writes no `Actions` class.

## Devices, cursor and touch

- A phone, and a browser on a touch screen, show their own keyboard for a text or number field with focus. Elsewhere, to show the game's own (one typed on with a gamepad), read `world.Ui.Typing`: null while no field has focus, else `Element`, `Keys` (`UiKeys`: Text, Digits, Email and the rest), `X`, `Y`, `Width`, `Height` in the window's pixels, and `Asked`, which changes when the field gets focus and when it is pressed again; show the keyboard when `Asked` changes, hide it when `Typing` is null. The Steam package already shows Steam's keyboard on a Steam Deck.
- `Key` names a physical position under its US-layout name (`Key.W` is the same place on every layout). For typed text, use a text field or `world.ReadText()`; a text field your own code draws turns on the input method that Japanese, Chinese and Korean are typed with by `world.SetInputMethod(window, caret)`, and shows `world.CompositionOf(window)` at its caret.
- To read the keyboard and mouse directly: `InputState state = world.ReadInput();` then `state.IsDown(Key.W)`, `state.WasPressed(Key.Escape)` or `state.MousePressed.HasFlag(MouseButtons.Left)`. In the editor these read even when the Game panel lacks focus, while actions read only while it has focus. Prefer actions.
- Gamepads are read only through actions, and every connected pad drives player 0. Buttons are named by position: `South` is A on one pad and Cross on another. `context.Input.Rumble(strong, weak, seconds)` shakes them (0 to 1 each, real seconds), safe to call every frame (the same strengths only extend it); `StopRumble()`; Windows and Linux only.
- Touch: `context.Input.Touches` lists each finger on the game's picture this frame in the order they came down, those lifted this frame too: `Touch` has `Id` (same until it lifts), `Position`, `Start`, `Delta`, `Pressed`, `Released`, `Canceled`; in a fixed step, since the step before. Test with `world.SimulateTouch(id, TouchPhase.Started, position)`. The first finger is also the mouse: its pointer and its left button. So taps press UI and drive `Click` and `Point`: write no touch code for buttons. A Scroll View (`ScrollArea`) scrolls when a finger or the mouse drags its content, and keeps going for a moment when let go of while moving; a press that moves scrolls the list and clicks nothing, so write no drag code for lists. To make controls bigger on touch screens, style `.touch .button`. `world.Ui.Touch` reads or overrides whether the screen counts as touch.
- The cursor: `world.Cursor.Lock()`, `Hide()`, `Unlock()`, `Show()` and `IsLocked`. A locked cursor is held inside the game's window, and only while that window is in front; the engine takes it again when the window comes back, so don't lock it again on focus yourself. For the pointer over the game's picture, use `world.Input.Pointer`, which is null when the pointer is off the picture.
- A first-person or mouse-look camera takes no code. **Entity > Camera > First Person Shot** makes a `CameraShot` with `FirstPerson` (drag the player to its Target) and `LookControl` (its Look Action the game's `Player/Look`), and adds a `CameraDirector` to the scene's 3D cameras, which then show the live shot during Play. The mouse turns the view only while `world.Cursor.Lock()` holds the cursor; a stick always does. Walk the player the way it looks with `LookAngles look = world.Cameras.Look(world.Cameras.LiveShot(camera))`: `look.Forward` and `look.Right` lie along the ground, and `look.Facing` turns the body. `world.Cameras.SetLook(shot, look with { Pitch = look.Pitch + 2f })` kicks it up for recoil. A player spawned during Play is given to the shot with `world.Cameras.SetTarget(shot, player)` (0 clears it), and a lock-on target with `world.Cameras.SetLookAtTarget(shot, enemy)`; don't write the Target through `World.LayoutOf`. Never turn a directed camera's Transform yourself: the director puts it back every frame. A held gun or a second camera under the directed camera moves with it. A player moved by physics needs its `Rigidbody3D` set to `Interpolate`, or the view jumps with each physics step. `input.State(action).IsAmount` says a value is how far the mouse moved, not a stick's position.
- A third-person camera takes no code either. **Entity > Camera > Third Person Shot** makes the same with `ThirdPerson` in place of `FirstPerson`: the view orbits its Target's pivot (Pivot Offset) at its Distance, comes in front of Physics 3D's colliders on its Wall Layers at once and eases back out (the player's own collider never stops it; turn Avoid Walls off to do it in code), and its Zoom Action, a `Vector2` action on the mouse's `Scroll`, zooms between Min and Max Distance. Walk the player with `world.Cameras.Look` as above. A `LookAtTarget` on the shot locks on: its yaw turns toward that target and the view aims between the two.
- Tests: `menu.Resume.SimulateClick()`, `world.SimulateKey(Key.Space, down: true)` and `world.SimulateGamepad().Press(GamepadButton.South)` are read on the next frame.

## Rebinding and prompts

```csharp
RebindResult? done = await flow.Rebind(flow.World.Input, Actions.Player.Jump);   // null: Escape or Start canceled
if (done is { Clashes.Count: > 0 }) { /* another action of the map has that key too */ }
```

- Without listening: `input.Rebind(Actions.Player.Move, 0, BindingSource.Of(Key.I), part: "up")`. Undo with `input.ResetBinding(action)` or `input.ResetBindings()`. The player's own bindings are saved and restored by the engine.
- `input.Prompt(Actions.Player.Jump)` gives the key or button to press on the device last used (`Space`, `Cross`). Redraw hints when `input.DeviceChanged` is true. `input.LastDevice.Gamepad` is `Xbox`, `PlayStation`, `Nintendo` or `Other`.

## Localized UI text

- `Title.Localize(Strings.Menu.Play)`. `Strings.<Table>.<Entry>` is written by the build from the `.strings` tables: a key for an entry with no arguments, and a method taking each argument for one with arguments, `Coins.Localize(Strings.Hud.Coins(coins))`. Its parameters are the arguments the default language's text names, in its order (`{count}` is `count`, `{player name}` is `playerName`), so a wrong, missing or extra one is a build error. Never write the argument names as strings for such an entry.
- `Localize` and `world.Localization.Text(Strings.Hud.Coins(coins))` may be called every frame: the same string and arguments again do nothing and make no garbage. Do not keep the last value to compare it.
- Setting `Title.Text` afterwards stops the localization, as `Unlocalize()` does. `Format(key, ("name", value))` is for a string picked while the game runs (a `LocalizedString` set in the Inspector) or an entry with more than eight arguments, which stays a key (warning `ABYSS071`). A translation naming an argument its default text lacks is warning `ABYSS070`.

## Manual

- [UI documents and controls](https://abyssengine.net/docs/manual/ui/documents): making documents, the canvas, every control and its parts, Node layout, UI Document, modal documents, reference resolution, UI Panel in the world, UI Follow, navigation.
- [Style sheets](https://abyssengine.net/docs/manual/ui/style-sheets): selectors, properties, transitions and keyframes, variables, fonts, images, paths in a sheet, the theme, the Style Sheets panel.
- [Rich text and text effects](https://abyssengine.net/docs/manual/ui/rich-text): every tag and its values, effects and their strengths, outlines and glows, the typewriter and its members, plain text for what players type.
- [UI from code](https://abyssengine.net/docs/manual/ui/binding): the generated class, the full events table, `UiElement` members, open and close, panels in the world, templates, binding values, dropdowns, lists and preferences.
- [Input actions](https://abyssengine.net/docs/manual/input/actions): maps, bindings, dead zones, the Input settings page, the `settings/input.json` format, reading actions, actions made in code, rebinding, prompts.
- [Keyboard, mouse, touch and gamepads](https://abyssengine.net/docs/manual/input/devices): direct keyboard and mouse reads, key order, typed text, dropped files, the cursor, gamepad buttons and rumble, every finger on a touch screen, key names, simulating devices in tests.
- [Camera shots](https://abyssengine.net/docs/manual/graphics/camera-shots): the Camera Director, shots, priorities and blends, First Person, Third Person with walls, zoom and lock-on, Look Control and its fields, Look At Target, the 3D shake, `LiveShot`, `Look`, `SetLook`, `SetTarget` and `SetLookAtTarget`.
- [Languages and strings](https://abyssengine.net/docs/manual/localization/strings): string tables, `Strings` keys, plural forms and arguments, text in a UI document.
- [Player preferences](https://abyssengine.net/docs/manual/scripting/preferences): `[Preferences]` classes that bound settings save into.
- [Assets, identities and addresses](https://abyssengine.net/docs/manual/concepts/assets): sidecars and the `guid` that scenes use to name a document.
