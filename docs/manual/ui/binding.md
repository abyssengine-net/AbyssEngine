# UI from code

Each UI document has a C# class. The build writes one half from the document, and you write the other to handle events and change elements.

## A document's class

The build writes a member for each named element and a `partial void` for each event. Implement the handlers you need in your half:

```csharp
partial class MainMenuView
{
    partial void OnShown() => Title.Text = "Abyss";

    partial void OnPlayClicked() => Log.Info("Play");
}
```

**Create Script** in the document's Inspector writes your half to `scripts`. A member is the element's name as an identifier, so `Play Button` is `PlayButton`. A misspelled handler is a compile error.

## Events

`Play`, `Music`, `Volume`, `Name`, `Age` and `Quality` stand for element names.

| Handler | Called when |
| --- | --- |
| `OnPlayClicked()` | A [button](documents.md#control-components) is clicked, or pressed with a key or gamepad |
| `OnPlayPressed()` | The left mouse button goes down on a button |
| `OnMusicToggled(bool on)` | A toggle turns on or off |
| `OnVolumeChanged(float value)` | A [slider](documents.md#slider) moves, at every step of a drag |
| `OnVolumeChangeEnded(float value)` | A slider is released, or stepped by a key |
| `OnNameChanged()`, `OnNameSubmitted(string text)` | A [text field](documents.md#ui-text-field) changes, or is submitted |
| `OnAgeChanged(double value)`, `OnAgeSubmitted(double value)` | A [number field](documents.md#ui-number-field) gets a number in its range, or is submitted |
| `OnQualityChanged(int index)` | The player picks a [dropdown](documents.md#ui-dropdown) option, by index from 0 |
| `OnShown()`, `OnHidden()` | The document is shown, or closed. Stopping the game closes it too. |
| `OnCancel()` | The player presses **Cancel** while the document is modal and on top |

Changes your code makes don't call handlers. Handlers run between frames on the engine thread, so they can change the world freely through `World`.

A system can poll instead. `world.Ui.Find<MainMenuView>()` returns the class of a shown document, or null, and `menu.Play.WasClicked` says whether the element was clicked since the last frame. `Find<T>(entity)` returns the one an entity's UI Document shows, such as a health bar with a [UI Follow](documents.md#ui-follow).

## Read and set elements

Each member is a `UiElement`. Setting one before its document is shown, or after it's removed, throws.

| Member | Description |
| --- | --- |
| `Text`, `SetText($"...")` | Its text. `SetText` makes no garbage, for text that changes every frame. |
| `Checked`, `Value`, `Number` | Whether a toggle is on, a slider's value, and a number field's number |
| `Password` | Whether a text field shows dots. Set it to `false` to show what was typed. |
| `Picked`, `PickedText`, `Options`, `SetOptions(words)` | A dropdown's selected index from 0, its text, and the options |
| `Open()`, `Close()`, `IsOpen` | A dropdown's list |
| `Focus()`, `Focused` | Gives it focus, and whether it has focus |
| `SetImage(image, region)`, `ClearImage()` | Draws an image or part of one, or removes it |
| `MoveTo(at)` | Places it by its left and top |
| `ClearStyle(field)` | Gives a value set from code back to its style sheets |
| `AddClass`, `RemoveClass`, `ToggleClass`, `HasClass` | Its [classes](#classes) |
| `Material` | Its [material](#elements-drawn-by-a-material) |
| `Exists`, `Entity` | Whether it exists, and its entity |

### Classes

Changing a class restyles the element in the same frame, with the sheet's transitions:

```csharp
Health.ToggleClass("low", hitPoints < 20);   // on while low, off otherwise
```

### Images and places

`SetImage` draws an image you loaded or made with `CreateImage` (see [Load assets from code](../concepts/assets.md#load-assets-from-code)). `ImageRegion.At(x, y, width, height)` picks a rectangle of it, in pixels, as in `Icon.SetImage(sheet, ImageRegion.At(0, 0, 48, 48))`.

`world.Ui.Pointer` is the pointer's position in document units, or null outside the game. Pass it to `MoveTo` to place a tooltip. `SetImage`, `MoveTo` and what a [tween](../animation/tweens.md#ui-elements-and-style-sheets) leaves override the element's style sheets, through a hover or a class that restyles it. `ClearStyle` gives a value back to them, as removing a style from a web page's element does: `Tooltip.ClearStyle(Fields.Node.Left)`.

### Elements drawn by a material

`Material` sets an element's UI material (see [Material](documents.md#material)). Elements with the same material share it, so copy it to change one:

```csharp
MaterialId bar = World.CopyMaterial(World.LoadMaterial(Addresses.Ui.Fill));
World.Set(bar, Shaders.HealthBar.Fill, hitPoints / 100f);   // shaders/health_bar.wesl, made from the UI shader
Health.Material = bar;
```

## Show and hide documents

A [UI Document](documents.md#ui-document) shows a document from a scene. Your code can open one too:

```csharp
ulong inventory = world.Ui.Open<InventoryScreen>(modal: true);
world.Ui.Close(inventory);
```

`Open<T>` shows the document from the next frame on a new entity, and returns the entity. `modal: true` makes it a [modal document](documents.md#ui-document), and `sortOrder:` draws it above lower orders.

### Panels in the world

**Submit** engages the [UI Panel](documents.md#ui-panel) in front of the player when nothing has focus. If your UI map is off, engage it from your own action:

```csharp
ulong panel = world.Ui.PanelInFront;
if (input.Pressed(Actions.Player.Interact) && panel != 0)
{
    world.Ui.Engage(panel);
}
```

`PanelInFront` is the panel at the center of the screen, or else the closest one, or 0. `Engage` focuses the panel's first element and turns on the UI map until **Cancel** or `world.Ui.Release()`.

## Templates

`Add<T>()` creates a document inside an element while the game runs, as its last child, and returns the instance's class:

```csharp
ItemCardView card = Cards.Add<ItemCardView>();
```

Each instance hears its own buttons. It's styled by the theme, then the outer document's sheets, then its own. `Cards.Items` lists the instances in order. `card.Remove()` removes one, and `Cards.Clear()` removes them all. A template placed in the editor (see [Controls](documents.md#controls)) is a member of the outer class, typed as its template's class.

## Bind elements to data

`Bind` keeps an element in sync with a value. The first function reads the value, and the second gets the player's change:

```csharp
Volume.Bind(() => audio.Volume, value => audio.Volume = value);   // a slider
Music.Bind(() => audio.Music, on => audio.Music = on);            // a toggle
Score.Bind(() => $"Score: {score}");                              // a label
Age.Bind(() => player.Age, age => player.Age = age);               // a number field
```

A binding updates the element only when the value changed, so any field or property works. `Unbind()` removes it. A text binding makes a string each frame, so use `SetText` for text that changes every frame.

### Dropdowns

Your code can set a dropdown's options and bind its selected index, as in a language menu:

```csharp
partial void OnShown()
{
    Language[] languages = [.. World.Localization.Languages];
    LanguageMenu.SetOptions(languages.Select(each => each.NativeName));
    LanguageMenu.Bind(
        () => Array.IndexOf(languages, World.Localization.Language),
        picked => World.Localization.Language = languages[picked]);
}
```

`SetOptions` copies the first option for each extra one.

### A list

Bind a panel to a list for one template instance per item, added and removed with the items:

```csharp
Cards.Bind(items, (ItemCardView card, Item item) => card.Show(item, this));
```

### Settings kept between runs

Bind elements to `World.Preferences.Use<T>()`. The settings save when the player releases a slider, turns a toggle or types a letter, and again when the game stops:

```csharp
GameSettings settings = World.Preferences.Use<GameSettings>();
Music.Bind(() => settings.Music, on => settings.Music = on);
```

See [Player preferences](../scripting/preferences.md).

## Test a game's interface

In a test, `menu.Play.SimulateClick()` clicks a button or turns a toggle. The handler runs on the next step. For keys, the mouse and gamepads, see [Testing input](../input/devices.md#testing-input).

## In the Scripting API

- [UiView](../../api/abyss.core.uiview.md): a document's class.
- [UiElement](../../api/abyss.core.uielement.md): an element, its text, classes, image, value and bindings.
- [GameUi](../../api/abyss.core.gameui.md): `world.Ui`, documents opened, closed and found, and panels engaged.
- [ImageRegion](../../api/abyss.core.imageregion.md): a piece of an image.

## See also

- [UI documents and controls](documents.md)
- [Style sheets](style-sheets.md)
- [Player preferences](../scripting/preferences.md)
