# UI from code

Each UI document has a C# class. The build writes one half from the document, and you write the other to handle events and change elements.

## A document's class

The build writes a member for each named element and a `partial void` for each event. Implement the handlers you need in your half:

```csharp
// assets/ui/main menu.ui names its class MainMenu; the build writes Title, Play and the partials.
partial class MainMenu
{
    partial void OnShown() => Title.Text = "Abyss";

    partial void OnPlayClicked() => Log.Info("Play");
}
```

**Create Script** in the document's Inspector writes your half to `scripts/MainMenu.cs`, with the handlers as comments (see [The document's Inspector](documents.md#the-documents-inspector)).

- A member is the element's name as an identifier: `Play Button` is `PlayButton`. Unnamed elements have no member. A name that's taken, such as `World` or `Root`, gets a number.
- A misspelled handler, or one left behind by a renamed element, is a compile error.

## Events

`Play`, `Music`, `Volume`, `Name` and `Quality` stand for element names.

| Element | Handler | Called when |
| --- | --- | --- |
| [Button](documents.md#button) | `OnPlayClicked()` | It's clicked, or pressed with a key or gamepad |
| | `OnPlayPressed()` | The left mouse button goes down on it |
| Toggle ([Checkbox](documents.md#checkbox)) | `OnMusicToggled(bool on)` | It's turned on or off |
| [Slider](documents.md#slider) | `OnVolumeChanged(float value)` | It moves, at every step of a drag |
| | `OnVolumeChangeEnded(float value)` | It's released, or stepped by a key |
| [Text field](documents.md#ui-text-field) | `OnNameChanged()` | Its `Text` changes |
| | `OnNameSubmitted(string text)` | It's submitted |
| [Dropdown](documents.md#ui-dropdown) | `OnQualityChanged(int index)` | The player picks an option, by index from 0 |
| The document | `OnShown()` | It's shown |
| | `OnHidden()` | It's closed, its UI Document goes or names another document, or the game stops |
| | `OnCancel()` | The player presses **Cancel** while it's modal and on top |

A press comes as the mouse button goes down, as when an inventory slot picks up a stack. Keys and gamepads only click, and a disabled button isn't pressed. Changes your code makes don't call handlers.

```csharp
partial class Settings
{
    partial void OnShown()
    {
        Music.Checked = true;
        Volume.Value = 0.5f;
    }

    partial void OnMusicToggled(bool on) => Log.Info(on ? "Music on" : "Music off");

    partial void OnVolumeChangeEnded(float value) => Log.Info($"Volume {value:P0}");

    partial void OnNameSubmitted(string text) => Log.Info($"Hello, {text}");
}
```

Handlers run between frames on the engine thread (see [Code that is not a system](../concepts/csharp.md#code-that-is-not-a-system)), so they can change the world freely. Async work they start stops with the game. The class reaches the world through `World`.

### Asking from a system

A system can poll instead. `world.Ui.Find<T>()` returns the class of a shown document, and an element says whether it was clicked or pressed since the last frame:

```csharp
MainMenu? menu = world.Ui.Find<MainMenu>();
if (menu is not null && menu.Play.WasClicked)
{
    // ...
}
```

With several copies shown, `Find` returns the first. `Find<T>(entity)` returns the one an entity's UI Document shows, such as a health bar with a [UI Follow](documents.md#ui-follow):

```csharp
world.Ui.Find<HealthBar>(enemy)?.Fill.ToggleClass("low", hitPoints < 20);
```

## Read and set elements

Each member is a `UiElement`.

| Member | Description |
| --- | --- |
| `Text` | Its text |
| `SetText($"...")` | Sets text without making a string |
| `Checked` | Whether a toggle is on |
| `Value` | A slider's value, kept in its range |
| `Picked`, `PickedText` | A dropdown's selected index from 0, and its text |
| `Options`, `SetOptions(words)` | A dropdown's options |
| `Open()`, `Close()`, `IsOpen` | A dropdown's list |
| `Focus()`, `Focused` | Gives it focus, and whether it has focus |
| `SetImage(image, region)`, `ClearImage()` | Draws an image or part of one, or removes it |
| `MoveTo(at)` | Places it by its left and top |
| `AddClass`, `RemoveClass`, `ToggleClass`, `HasClass` | Its [classes](#classes) |
| `Material` | Its [material](#elements-drawn-by-a-material) |
| `Exists`, `Entity` | Whether it exists, and its entity |

Setting an element before its document is shown, or after it's removed, throws.

### Text that changes every frame

`SetText` with an interpolated string makes no garbage, and skips layout when the text hasn't changed. It also takes a span of characters or UTF-8 bytes.

```csharp
Score.SetText($"Score: {score}");
Timer.SetText($"{seconds:F1} s");
```

### Classes

Changing a class restyles the element in the same frame, with the sheet's transitions, and makes no garbage. A class name can't contain spaces.

```csharp
Health.ToggleClass("low", hitPoints < 20);   // on while low, off otherwise
Card.AddClass("picked");
bool open = Door.ToggleClass("open");        // on where it was off, and says which
```

### Images and places

`SetImage` draws an image you loaded or made with `CreateImage` (see [Load assets from code](../concepts/assets.md#load-assets-from-code)). `ImageRegion.At(x, y, width, height)` picks a rectangle of it, in pixels:

```csharp
Icon.SetImage(sheet, ImageRegion.At(48 * column, 0, 48, 48));
```

`world.Ui.Pointer` is the pointer's position in document units, or null outside the game. `MoveTo` places an absolutely positioned element by its left and top, such as a tooltip:

```csharp
if (World.Ui.Pointer is Vector2 at)
{
    Carried.MoveTo(at + new Vector2(10, 10));   // just off the pointer's tip, so it covers no click
}
```

`SetImage` and `MoveTo` override the element's style sheets.

### Elements drawn by a material

`Material` sets an element's UI material (see [Material](documents.md#material)). Elements with the same material share it, so copy it to change one:

```csharp
MaterialId bar = World.CopyMaterial(World.LoadMaterial(Addresses.Ui.Fill));
World.SetFloat(bar, "fill", hitPoints / 100f);
Health.Material = bar;
```

A mesh material is refused.

## Show and hide documents

A [UI Document](documents.md#ui-document) shows a document from a scene. Your code can open one too:

```csharp
ulong inventory = world.Ui.Open<InventoryScreen>(modal: true);   // the game's maps off, the UI map on
world.Ui.Close(inventory);
```

`Open<T>` shows the document on a new entity and returns the entity. It shows from the next frame, and calls `OnShown()`. `modal: true` makes it a [modal document](documents.md#modal-documents), and `sortOrder:` draws it above lower orders. `Open(id)` opens a document by its file's ID.

`Close` calls `OnHidden()`. Closing a closed document does nothing. All documents close when the game stops.

### Panels in the world

**Submit** engages the [UI Panel](documents.md#ui-panel) in front of the player when nothing has focus. If your UI map is off, engage it from your own action:

```csharp
ulong panel = world.Ui.PanelInFront;
if (input.Pressed(Actions.Player.Interact) && panel != 0)
{
    world.Ui.Engage(panel);
}
```

`PanelInFront` is the panel at the center of the screen, or else the closest one, or 0. `Engage` focuses the panel's first element and turns on the UI map until **Cancel** or `world.Ui.Release()`. **Cancel** also calls the panel's `OnCancel()`. `Engage` returns false while a modal document is shown, or if the panel has nothing to focus. `world.Ui.Engaged` is the engaged panel, or 0.

## Templates

`Add<T>()` creates a document inside an element while the game runs, as its last child, and returns the instance's class:

```csharp
partial class Inventory
{
    partial void OnAddClicked()
    {
        ItemCard card = Cards.Add<ItemCard>();
        card.Show(Stock[_next++ % Stock.Length], this);
    }

    partial void OnClearClicked() => Cards.Clear();
}

partial class ItemCard
{
    partial void OnCardClicked() => _inventory?.Pick(this);

    partial void OnDiscardClicked() => Remove();
}
```

Each instance hears its own buttons. It's part of the outer document for focus and modal documents. It's styled by the theme, then the outer document's sheets, then its own. So `.cards > .card` in the outer sheet places the cards, and a card's rules don't reach outside it.

`Cards.Items` lists the instances in order. `card.Remove()` removes one and calls its `OnHidden()`. `Cards.Clear()` removes them all.

A template placed in the editor (see [Templates: a document inside a document](documents.md#templates-a-document-inside-a-document)) is a member of the outer class, typed as its template's class:

```csharp
partial void OnShown()
{
    foreach (LevelButton level in (LevelButton[])[Level1, Level2, Level3])
    {
        level.Chosen += Pick;   // an event LevelButton's own half declares
    }
}
```

## Bind elements to data

`Bind` keeps an element in sync with a value. The first function reads the value, and the second gets the player's change:

```csharp
Volume.Bind(() => audio.Volume, value => audio.Volume = value);   // a slider
Quality.Bind(() => settings.Quality, picked => settings.Quality = picked); // a dropdown, by its option's place
Music.Bind(() => audio.Music, on => audio.Music = on);            // a toggle
PlayerName.Bind(() => profile.Name, name => profile.Name = name); // a text field, a letter at a time
Score.Bind(() => $"Score: {score}");                              // a label
```

A binding reads its value between frames and updates the element only when it changed, so any field or property works. Binding again replaces the old binding, and `Unbind()` removes it. A text binding makes a string each frame, so use `SetText` for text that changes every frame.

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

`SetOptions` reuses the existing options and copies the first for each extra one. The selection stays, or moves to the last option. A slider binds to a whole number the same way.

### A list

Bind a panel to a list for one template instance per item, added and removed with the items:

```csharp
Cards.Bind(items, (ItemCard card, Item item) => card.Show(item, this));   // items.Add makes a card
```

Items are matched as their type compares them: a class by reference, a record by value. A card you remove while its item is still in the list comes back.

### Settings kept between runs

Bind elements to `World.Preferences.Use<T>()`. The settings save when the player releases a slider, turns a toggle or types a letter, and again when the game stops:

```csharp
partial void OnShown()
{
    GameSettings settings = World.Preferences.Use<GameSettings>();
    Music.Bind(() => settings.Music, on => settings.Music = on);
    Volume.Bind(() => settings.Volume, value => settings.Volume = value);
}
```

See [Player preferences](../scripting/preferences.md).

## Test a game's interface

In a test, `SimulateClick` clicks a button or turns a toggle. The handler runs on the next step:

```csharp
menu.Play.SimulateClick();
```

For keys, the mouse and gamepads, see [Testing input](../input/devices.md#testing-input).

## In the Scripting API

- [UiView](../../api/abyss.core.uiview.md): a document's class.
- [UiElement](../../api/abyss.core.uielement.md): an element, its text, classes, image, value and bindings.
- [GameUi](../../api/abyss.core.gameui.md): `world.Ui`, documents opened, closed and found, and panels engaged.
- [UiEventKind](../../api/abyss.core.uieventkind.md): what an element can do.
- [UiTextHandler](../../api/abyss.core.uitexthandler.md) and [ImageRegion](../../api/abyss.core.imageregion.md): text set without garbage, and a piece of an image.

## See also

- [UI documents and controls](documents.md)
- [Style sheets](style-sheets.md)
- [Player preferences](../scripting/preferences.md)
