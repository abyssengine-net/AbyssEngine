# UiElement

Class in `Abyss.Core`, from `Abyss.Core`.

An element of a shown UI document, found by the identity the document gave it: what a document's class names each element as, one for each element shown, so `Title.Text = "Paused";` sets its own text.

```csharp
public sealed class UiElement
```

## Properties

### Entity

```csharp
public ulong Entity { get; }
```

The entity it is; zero for none - an element its document no longer has.

### Exists

```csharp
public bool Exists { get; }
```

Whether it is there.

### Material

```csharp
public MaterialId? Material { get; set; }
```

The material it is drawn with - above its background and its image, below its text - or null for none. Set, it is drawn with that one: a material running a UI shader, which one shared by several elements draws for all of them; [`World.CopyMaterial`](abyss.core.world.md#copymaterial) gives one element values of its own.

**Exceptions**

- `InvalidOperationException`: The element is not there.
- `ArgumentException`: The material runs Bevy's own surface, which draws no UI element.

### Text

```csharp
public string Text { get; set; }
```

What it says; empty for one with no text; a Digits or Phone field's with its digits 0 to 9, whatever script the player typed them in; a [`UiElement.Password`](abyss.core.uielement.md#password) field's as typed, not its dots. Set, it says that, and an element with no text is given some.

**Exceptions**

- `InvalidOperationException`: It is not there.

Read, it is a string made for the asking; to set text that changes every frame, see [`UiElement.SetText`](abyss.core.uielement.md#settext).

### Items

```csharp
public IReadOnlyList<UiView> Items { get; }
```

The template instances made under this element, in the order they were made; see [`UiElement.Add`](abyss.core.uielement.md#addt).

### WasClicked

```csharp
public bool WasClicked { get; }
```

Whether it was clicked since the frame before: asked from a system as a key is.

### WasPressed

```csharp
public bool WasPressed { get; }
```

Whether it was pressed down by the mouse since the frame before, let go of or not: asked from a system as a key is.

### WasTextRevealed

```csharp
public bool WasTextRevealed { get; }
```

Whether its typewriter (`-abyss-text-reveal`) showed its last letter since the frame before: when a "next" arrow can appear.

### TextRevealed

```csharp
public bool TextRevealed { get; }
```

Whether all of its text is shown: its typewriter has shown its last letter, or it has none.

### Focused

```csharp
public bool Focused { get; }
```

Whether it has the interface's focus: what the keyboard and the gamepad press.

### Checked

```csharp
public bool Checked { get; set; }
```

Whether it is on, for a toggle: set, it is turned on or off, and its class is not told - the code setting it knows. False for what is no toggle, which setting leaves as it is.

**Exceptions**

- `InvalidOperationException`: It is not there, as it is set.

### Value

```csharp
public float Value { get; set; }
```

A slider's value: set, it is moved there, kept in its range, and its class is not told - the code setting it knows. Zero for what is no slider, which setting leaves as it is.

**Exceptions**

- `InvalidOperationException`: It is not there, as it is set.

### Number

```csharp
public double Number { get; set; }
```

A number field's number, which the game reads instead of its text: set, it is kept in the field's range - whole, for a field of whole numbers - and written as the player's system writes numbers, and its class is not told, the code setting it knows. A value that is no number (NaN, an infinity) is left out. Zero for what is no number field, which setting leaves as it is.

**Exceptions**

- `InvalidOperationException`: It is not there, as it is set.

### Password

```csharp
public bool Password { get; set; }
```

Whether a text field shows a dot for each character, as a password field does; [`UiElement.Text`](abyss.core.uielement.md#text) still reads what was typed. Set it false to show what was typed, as a show-password button does: the text stays as it is and its class is not told. False for what is no text field, which setting leaves as it is.

**Exceptions**

- `InvalidOperationException`: It is not there, as it is set.

### Picked

```csharp
public int Picked { get; set; }
```

A dropdown's picked option, by its place among its options from zero: set, that option is picked - the first for a place below zero, the last where it has fewer - and its class is not told, the code setting it knows. Zero for what is no dropdown, which setting leaves as it is.

**Exceptions**

- `InvalidOperationException`: It is not there, as it is set.

### PickedText

```csharp
public string PickedText { get; }
```

The words of a dropdown's picked option, as its label says them; empty for what is no dropdown, or has no options.

### Options

```csharp
public IReadOnlyList<string> Options { get; }
```

The words of each of a dropdown's options, in order; none for what is no dropdown.

### IsOpen

```csharp
public bool IsOpen { get; }
```

Whether a dropdown's list is open; false for what is no dropdown.

## Methods

### SetText

```csharp
public void SetText(ref UiTextHandler text)
```

Gives it text written as an interpolated string, making no string: `Score.SetText($"Score: {score}")`, `Timer.SetText($"{seconds:F1} s")`. [`UiTextHandler`](abyss.core.uitexthandler.md) writes each piece into a borrowed buffer, so text changing every frame costs no garbage. Text it already says is no change.

**Parameters**

- `text`

**Exceptions**

- `InvalidOperationException`: It is not there.

### SetText

```csharp
public void SetText(scoped ReadOnlySpan<char> text)
```

Gives it the text in `text`, from a buffer of the caller's: no string is made.

**Parameters**

- `text`

**Exceptions**

- `InvalidOperationException`: It is not there.

### Localize

```csharp
public void Localize(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
```

Makes what it says a string of the game's, in the player's language: `Title.Localize(Strings.Menu.Play)`, and for a string with arguments, `Coins.Localize(Strings.Hud.Coins(coins))` ([`UiElement.Localize`](abyss.core.uielement.md#localize-1)). The engine fills it now, and again as the language changes, with no code of the game's; given other arguments, it is filled with them. Text given it after, by [`UiElement.Text`](abyss.core.uielement.md#text) or [`SetText`](abyss.core.uielement.md#settext-1), is its own again; in a game that is not localized it keeps what it said. See [`Localization`](abyss.core.localization.md).

**Parameters**

- `key`
- `arguments`

**Exceptions**

- `InvalidOperationException`: It is not there.

### Localize

```csharp
public void Localize(in LocalizedText text)
```

Makes what it says a string of the game's with its arguments, as the build writes it with them: `Coins.Localize(Strings.Hud.Coins(coins))`. Asked every frame, it does nothing while the string and its arguments are the ones it shows; see [`Localize`](abyss.core.uielement.md#localize).

**Parameters**

- `text`

**Exceptions**

- `InvalidOperationException`: It is not there.

### Unlocalize

```csharp
public void Unlocalize()
```

Stops filling it from the game's strings ([`Localize`](abyss.core.uielement.md#localize)): it says its own words again, what it was written as.

**Exceptions**

- `InvalidOperationException`: It is not there.

### SetText

```csharp
public void SetText(scoped ReadOnlySpan<byte> utf8)
```

Gives it the text `utf8` says, as UTF-8 - what `Utf8.TryWrite` writes.

**Parameters**

- `utf8`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: It is not UTF-8.

### SetImage

```csharp
public void SetImage(ImageId image, ImageRegion? region = null)
```

Draws `image` in it, made ([`CreateImage`](abyss.core.assetaccess.md#createimage)) or loaded, or the rectangle `region` of it in its pixels: an icon from a sheet, a cell of an atlas. Drawn as its sheet draws an image, over its stylesheets, as a style a page's script sets. What it draws already is no change.

**Parameters**

- `image`
- `region`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: `AbyssStatus.InvalidUiRequest` for a region that is no rectangle - a number that is not one, a corner left of or above the image, or one past the other - and the image's own for an id that names none.

### SetFont

```csharp
public void SetFont(FontAddress font)
```

Draws its text in the font `font` names - a `.ttf`, an `.otf`, or what an importer made of a file, a bitmap font's `.fnt` - as its sheet's `font-family` would, over its stylesheets, as a style a page's script sets: `line.SetFont(Addresses.Fonts.Titans)`. Its runs' fonts, bold or slanted by their tags, follow it. What it draws in already is no change.

**Parameters**

- `font`

**Exceptions**

- `InvalidOperationException`: It is not there.

### ClearImage

```csharp
public void ClearImage()
```

Draws no image in it: Bevy's transparent one, as an element given none draws.

**Exceptions**

- `InvalidOperationException`: It is not there.

### MoveTo

```csharp
public void MoveTo(Vector2 at)
```

Puts it at `at` from its parent's top-left, in its document's units ([`GameUi.Pointer`](abyss.core.gameui.md#pointer)'s), as its left and top, where its sheet places it absolutely: a stack carried under the pointer, a tooltip. Set over its stylesheets. Where it is already is no change.

**Parameters**

- `at`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: `AbyssStatus.InvalidUiRequest` for a place that is no number.

### ClearStyle\<T\>

```csharp
public void ClearStyle<T>(Field<T> field) where T : unmanaged
```

Gives `field` back to its stylesheets: what the game's code set of it over them, where a tween left it or [`UiElement.MoveTo`](abyss.core.uielement.md#moveto) put it, is drawn no more, and the rules that select it are, as a page's script removing a property from an element's style: `Button.ClearStyle(Fields.BackgroundColor.Color)` once a flash of it is over, so its `:hover` lights it again. A sheet's transition of it runs from where it was. What nothing holds is no change.

**Type parameters**

- `T`

**Parameters**

- `field`

**Exceptions**

- `InvalidOperationException`: It is not there.

A tween still moving the field holds it again as it ends.

### AddClass

```csharp
public void AddClass(string name)
```

Gives it the class `name`, which a stylesheet's `.name` selects, as an HTML element is given one: `Health.AddClass("low")`. A class it has already is no change.

**Parameters**

- `name`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: The name is no class: empty, or holding a space.

Its other classes stay. The engine restyles it in the frame, with the sheet's transitions.

### RemoveClass

```csharp
public void RemoveClass(string name)
```

Takes the class `name` away from it; one it has not is no change.

**Parameters**

- `name`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: The name is no class: empty, or holding a space.

### ToggleClass

```csharp
public bool ToggleClass(string name)
```

Gives it the class `name` where it has it not, takes it away where it has, and says whether it has it now.

**Parameters**

- `name`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: The name is no class: empty, or holding a space.

### ToggleClass

```csharp
public void ToggleClass(string name, bool on)
```

Gives it the class `name` where `on`, and takes it away where not: `Door.ToggleClass("open", isOpen)`.

**Parameters**

- `name`
- `on`

**Exceptions**

- `InvalidOperationException`: It is not there.
- `AbyssException`: The name is no class: empty, or holding a space.

### HasClass

```csharp
public bool HasClass(string name)
```

Whether it has the class `name`, its own or one the engine gives it as its state is - `rtl` and `touch` on a document's top, `open` on an open dropdown; an element that is not there has none.

**Parameters**

- `name`

**Exceptions**

- `AbyssException`: The name is no class: empty, or holding a space.

### Add\<T\>

```csharp
public T Add<T>() where T : UiView
```

Makes an instance of the UI document whose class is `T` under this element, after what is in it: a template, a card in a panel of cards, part of this document from then on, and its class, given back, hearing its elements. Shown at once where its document has loaded, else once it has.

**Type parameters**

- `T`: The template's class, which the build makes of its document.

**Exceptions**

- `InvalidOperationException`: This element is not there, nor part of a document shown; or `T` is no UI document's class.

### Clear

```csharp
public void Clear()
```

Takes every template instance made under this element away, each class told it is hidden.

### Bind

```csharp
public void Bind(Func<float> read, Action<float>? write = null)
```

Binds a slider to what the game holds: moved to what `read` says, between frames, where it says otherwise; and, given `write`, each value the player moves it to written - `Volume.Bind(() => audio.Volume, value => audio.Volume = value)`. A setting [`Preferences.Use`](abyss.core.preferences.md#uset) gave is saved as the slider is let go of. A number field is bound to a number as it is to a `double`.

**Parameters**

- `read`
- `write`

**Exceptions**

- `InvalidOperationException`: It is not there, is part of no document shown, or is neither a slider nor a number field.

One binding an element: binding it again lets go of the one before. A binding goes with its document, or with [`UiElement.Unbind`](abyss.core.uielement.md#unbind).

### Bind

```csharp
public void Bind(Func<int> read, Action<int>? write = null)
```

Binds a dropdown to what the game holds: its option at the place `read` says picked where it says otherwise, and, given `write`, the place of each option the player picks written - `Quality.Bind(() => settings.Quality, picked => settings.Quality = picked)`, saved as it is picked where it is a setting [`Preferences.Use`](abyss.core.preferences.md#uset) gave. A slider or a number field is bound to a whole number as to any number, its value rounded as it is written.

**Parameters**

- `read`
- `write`

**Exceptions**

- `InvalidOperationException`: It is not there, is part of no document shown, or is no dropdown, slider or number field.

As [`Bind`](abyss.core.uielement.md#bind).

### Bind

```csharp
public void Bind(Func<double> read, Action<double>? write = null)
```

Binds a number field to what the game holds: showing what `read` says, written as the player's system writes numbers, where it says otherwise; and, given `write`, each number in its range the player types written - `Price.Bind(() => shop.Price, price => shop.Price = price)` - saved as it is typed where it is a setting [`Preferences.Use`](abyss.core.preferences.md#uset) gave. A slider is bound to it as to a `float`.

**Parameters**

- `read`
- `write`

**Exceptions**

- `InvalidOperationException`: It is not there, is part of no document shown, or is neither a number field nor a slider.

As [`Bind`](abyss.core.uielement.md#bind).

### Bind

```csharp
public void Bind(Func<bool> read, Action<bool>? write = null)
```

Binds a toggle to what the game holds: turned to what `read` says where it says otherwise, and, given `write`, what the player turns it to written - saved as it is turned, where it is a setting [`Preferences.Use`](abyss.core.preferences.md#uset) gave.

**Parameters**

- `read`
- `write`

**Exceptions**

- `InvalidOperationException`: It is not there, is part of no document shown, or is no toggle.

As [`Bind`](abyss.core.uielement.md#bind).

### Bind

```csharp
public void Bind(Func<string> read, Action<string>? write = null)
```

Binds its text to what the game holds: a label's - `Score.Bind(() => $"Score: {score}")` - or a text field's, which, given `write`, writes what the player types, a letter at a time, saved as it is typed where it is a setting [`Preferences.Use`](abyss.core.preferences.md#uset) gave.

**Parameters**

- `read`
- `write`

**Exceptions**

- `InvalidOperationException`: It is not there, or is part of no document shown.

As [`Bind`](abyss.core.uielement.md#bind). What `read` gives is a string made each frame; text that changes every frame is [`UiElement.SetText`](abyss.core.uielement.md#settext)'s, which makes none.

### Bind\<TView, TItem\>

```csharp
public void Bind<TView, TItem>(IReadOnlyList<TItem> items, Action<TView, TItem> show) where TView : UiView
```

Binds this element to a list: one instance of `TView`'s document under it for each item, in order, each shown its item by `show`: `Cards.Bind(items, (ItemCard card, Item item) => card.Show(item))`. Compared between frames: an item added gets a card, one taken out loses it, and the cards follow its order.

**Type parameters**

- `TView`: The template's class, which the build makes of its document.
- `TItem`: What the list holds.

**Parameters**

- `items`
- `show`

**Exceptions**

- `InvalidOperationException`: It is not there, or is part of no document shown; or `TView` is no UI document's class.

Items are told apart as their type tells two apart, alike ones by order; a card taken away while its item is listed is made again. Otherwise as [`Bind`](abyss.core.uielement.md#bind); unbound, the cards stay.

### Unbind

```csharp
public bool Unbind()
```

Lets go of its binding, leaving it as it is; whether it had one.

### RevealText

```csharp
public void RevealText()
```

Shows all of its text at once where its typewriter is revealing it, as a player skipping a line asks; [`UiElement.WasTextRevealed`](abyss.core.uielement.md#wastextrevealed) says so as it is next drawn.

### SetOptions

```csharp
public void SetOptions(IEnumerable<string> options)
```

Gives a dropdown these options, in order: `Language.SetOptions(languages.Select(each => each.NativeName))`. Options past what it had are copies of its first, extra ones are taken away, and each loses any localized text. The option picked stays where it still is, else the last is picked.

**Parameters**

- `options`

**Exceptions**

- `InvalidOperationException`: It is not there, or is no dropdown.
- `ArgumentException`: An option holds U+001E, which ends each option's words as they cross to the engine.

### Open

```csharp
public void Open()
```

Opens a dropdown's list, where it opens, focus on the picked option, as a click on it would.

**Exceptions**

- `InvalidOperationException`: It is not there, or is no dropdown.

### Close

```csharp
public void Close()
```

Closes a dropdown's list as it is, nothing picked, focus back on the dropdown.

**Exceptions**

- `InvalidOperationException`: It is not there, or is no dropdown.

### SimulateClick

```csharp
public void SimulateClick()
```

Presses it as a click on it would - a button clicked, a toggle turned - heard on the next step: for a test of a game's interface.

**Exceptions**

- `InvalidOperationException`: It is not there.

### Focus

```csharp
public void Focus()
```

Gives it the interface's focus, so Enter presses it where it is a button.

**Exceptions**

- `InvalidOperationException`: It is not there.
