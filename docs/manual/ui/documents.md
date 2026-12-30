# UI documents and controls

A UI document holds a menu, a HUD or another screen of your interface. You build it from controls in the editor, style it with [style sheets](style-sheets.md), and show it from a scene or from code.

A document is a `.ui` file in `assets`, in the same format as scenes. Its elements are entities with Bevy's UI components, such as `Node`, `Text` and `Button`, laid out with flexbox, grid or block layout as on a web page. The build generates a C# class for each document (see [UI from code](binding.md)).

## Make a document

1. In the Project panel, choose **+ ▸ UI ▸ UI Document**.
2. Name it. `main menu.ui` gets the class `MainMenuView`.

A new document has a full-screen **Screen** column with a **Title** and a **Play** button, and a style sheet of the same name beside it.

## The document's Inspector

Select a `.ui` file in the Project panel to see it in the Inspector.

| Property | Description |
| --- | --- |
| **Class** | The generated class. It always ends in **View**: type `Settings` and it becomes `SettingsView`. Renaming it renames it in your script too. |
| **Elements** | Each named element, as the class names it. |
| **Style Sheets** | The sheets that style the document, in order. |
| **Classes** | Each element's classes, separated by spaces. |
| **Navigation** | Where keys and a gamepad move focus. See [Keys and a gamepad](#keys-and-a-gamepad). |

Below these are the handlers your script can implement, such as `partial void OnPlayClicked()`. **Create Script** writes your half of the class into `scripts`. You can move the script to any folder under `scripts` and put the class in any namespace, such as `MyGame.UI`: the generated half follows it. Declaring the same class partial in two namespaces fails the build, since the build can't tell which one belongs to the document.

## Edit a document

Double-click a document in the Project panel. The Hierarchy lists its elements, the Scene panel shows it on a canvas, and the Style Sheets panel opens behind the Hierarchy. The bar at the top of the Hierarchy takes you back to the scene. Ctrl+S saves the document. Saved during Play, it reloads in the running game.

The row at the top of the Scene panel sets the screen size to lay out at. **:hover**, **:focus**, **:active** and **:checked** hold the selected element in that state, and **Phone** shows the document as on a touch screen.

| Action | Result |
| --- | --- |
| Click | Selects the element. Click again to select the one beneath. |
| Drag an element | Moves it |
| Drag the handles | Resizes the selection |
| Double-click text | Edits it in place |
| Mouse wheel, middle drag | Zooms, pans |
| F | Frames the screen |

## Controls

While a document is open, the Hierarchy's **+** menu lists **UI** controls. The first control of each kind adds its style rules to the project theme, `ui/theme.css`, so every document's controls look alike. Undo takes the rules out again with the control, unless you've changed the theme in another editor since.

| Control | Parts | Classes |
| --- | --- | --- |
| **Panel** | A column with padding and a gap | `panel` |
| **Text** | A line of [Text](#text) | `text` |
| **Image** | A 128-pixel square for an image | `image` |
| **Button** | A [Button](#control-components) with a **Label** | `button`, `button-label` |
| **Toggle** | A [Checkbox](#control-components) row with a **Box** and a **Label** | `toggle`, `toggle-box`, `toggle-label` |
| **Slider** | A [Slider](#slider) with a **Rail**, and a **Handle** in a **Track** | `slider`, `slider-rail`, `slider-handle` |
| **Dropdown** | A [UI Dropdown](#ui-dropdown) with a **Label**, an **Arrow** and a **List** | `dropdown`, `dropdown-label`, `dropdown-arrow`, `dropdown-list`, `dropdown-option` |
| **Scroll View** | A [Scroll Area](#control-components) with an **Item** | `scroll-view`, `scroll-item` |
| **Text Field** | A [UI Text Field](#ui-text-field) | `text-field` |
| **Number Field** | A [UI Number Field](#ui-number-field) | `number-field` |

To place one document inside another, drag its `.ui` file onto the Hierarchy or canvas. It works like a prefab: changes you make to the instance's text, classes or values stay on that instance, and everything else follows the original.

## Node

**Node** is an element's layout: display, position, flex, alignment, size, margin, padding, border and grid. A length has its unit in the same box: **px**, **%**, **vw**, **vh** or **auto**. A violet dot marks a value a style sheet sets (see [Rules in an element's Inspector](style-sheets.md#rules-in-an-elements-inspector)).

### Background

**Background** fills the element with layers, drawn in order. Add one with **+**.

| Layer | Description |
| --- | --- |
| **Color** | One color. |
| **Gradient** | **Linear**, **Radial** or **Conic**. Click the bar to add a stop. |
| **Image** | An image, stretched, tiled, 9-sliced or at its own size. |

## Transform and opacity

| Component | Description |
| --- | --- |
| **UI Transform** | Moves, rotates and scales an element after layout, without moving other elements. |
| **UI Transform Origin** | The point the transform rotates and scales around. The default is the center. |
| **UI Opacity** | Fades the element and its children. It stays clickable at any opacity. |

## Text

**Text** is what an element says. Type it in the Inspector, or double-click it on the canvas. Text uses Roboto until a style sheet names another font (see [Fonts](style-sheets.md#fonts)). To translate it, click **Localize** on the **Text** row (see [Text in a UI document](../localization/strings.md#text-in-a-ui-document)).

| Component | Description |
| --- | --- |
| **Text Font** | The font size, weight and style. |
| **Text Color** | The color of the text. |
| **Text Layout** | The alignment, and where long lines break. |
| **Line Height** | The distance between lines. |
| **Letter Spacing** | The space between letters. |

## Control components

| Component | Description |
| --- | --- |
| **Button** | Pressed by a click, or by **Submit** while it has focus. |
| **Checkbox** | Turns on or off when clicked. While on, `:checked` selects it. |
| **Scroll Area** | Scrolls its content with the mouse wheel, and when a finger or the mouse drags it. A press that moves scrolls the content and doesn't press what it started on; one that starts on a slider or a text field moves that instead. Let go while the content is moving and it keeps going, slowing to a stop; a press stops it. Keys and a gamepad scroll what they focus into view. Set its Node's overflow to **Scroll**. |
| **UI Scrollbar** | How the scrollbar of an element whose overflow is **Scroll** looks: its thumb's and track's colors, and its width. The bar shows while the content is bigger than the element. Drag the thumb, or click the track to move a page. |

### Slider

A **Slider** holds a value in a range. Drag the thumb or press the track. The arrow keys step it while it has focus.

| Component | Description |
| --- | --- |
| **Slider Value** | The current value. |
| **Slider Range** | **Start** and **End**. The default is 0 to 1. |
| **Slider Step** | How far one key press moves it. For a range of 0 to 1, a step of 0.1 gives ten steps. |
| **Slider Thumb** | Marks the element that moves along the slider. |

### UI Text Field

A **UI Text Field** takes typed text. **Value** is the starting text, and **Max Characters** limits it (0 for no limit). **Content** sets what it takes:

| Content | Takes |
| --- | --- |
| **Text** | Anything |
| **Digits** | Digits only, such as a code or a PIN |
| **Phone** | Digits, spaces and `+ * # ( ) - . /` |
| **Email**, **Url** | Anything but spaces |

A character the field doesn't take is refused, whether it's typed or pasted. The player can type digits in their own script, such as Arabic ones; your code reads a Digits or Phone field's `Text` with digits 0 to 9.

Tick **Password** to show a dot for each character. Your code still reads what was typed from `Text`. With **Digits**, the field takes a PIN. Copy and cut do nothing in it. To add a show-password button, set the field's `Password` to `false` from code, and back to `true` to hide the text again.

On a phone, a field with focus opens the keyboard for its **Content**: a number pad for **Digits** and number fields, a phone pad for **Phone**, and a keyboard with `@` for **Email**. A number field that takes numbers below zero gets a keyboard with a minus, and a **Password** field gets the phone's password keyboard, which suggests nothing and learns nothing typed. Its **Done** key submits the field and closes the keyboard. On an iPhone, the number and phone pads have no Done key, so a bar with **Done** shows above them. A tap on empty space leaves the keyboard open; **Done**, a tap on another control, or Android's Back closes it, and a tap on the field opens it again. While the keyboard covers the field, what's in the documents on the screen slides up with it to show the field. Each document's root stays where it is, so its background still covers the screen. A [UI panel in the world](#ui-panel) or a document with a [UI Follow](#ui-follow) doesn't move; read `World.Display.OnScreenKeyboard` to move it yourself.

A web game on a phone or tablet does the same in the browser's keyboard. The browser opens it when the player taps a field, so a field your code focuses opens it only where the browser allows, and never on an iPhone. A field on a [UI panel in the world](#ui-panel) opens no keyboard in a browser.

Elsewhere no keyboard opens by itself. To show your own, such as one the player types on with a gamepad, read `World.Ui.Typing`. It's null while no text or number field has focus. Otherwise it gives the field, the keys it takes, where it's drawn in the window's pixels, and `Asked`, a number that changes when the field gets focus and when the player presses it again. Show your keyboard when `Asked` changes, and hide it when `Typing` is null. On a Steam Deck, the [Steam package](../steam/steam.md#steam-deck-keyboard) shows Steam's own keyboard this way.

While a text field has focus, the keyboard reaches only the **UI** input map, so W types a letter instead of moving the player. The mouse and gamepads still reach your other maps. A key still held when the field loses focus, such as the Enter that sent a chat line, is ignored by them until it's released.

### UI Number Field

A **UI Number Field** takes a number. **Content** is **Integer** for whole numbers or **Decimal**. **Min** and **Max** limit it, and with a Min of 0 or more no minus can be typed. **Value** is the starting number.

The field writes numbers the way the player's system does, with its decimal separator and digits: 2.5 shows as `2,5` where the system writes a comma. The player can type `.` or `,`, and it becomes the system's separator. Your code gets the number, never text to parse: read `Number`, [bind](binding.md#bind-elements-to-data) it, or handle its `Changed` event.

A number outside Min and Max can be typed but isn't reported. When the player presses Enter or leaves the field, it's moved into the range, and an empty field gets its last number back.

### UI Dropdown

A **UI Dropdown** shows the selected option and opens a list to pick another. Its parts are **UI Dropdown Label**, **UI Dropdown List** and a **UI Dropdown Option** for each option.

| Property | Description |
| --- | --- |
| **Picked** | The selected option. Code reads it as an index from 0. |
| **Opens** | **Under the Field**, **Centered** over a backdrop, or **Auto**, which centers it on touch screens. |

While open, the dropdown has the class `open`, and the selected option is `:checked`:

```css
.dropdown.open .dropdown-arrow { rotate: 180deg; }
.dropdown-option:checked { font-weight: 600; }
```

To read the pick or set options from code, see [Dropdowns](binding.md#dropdowns).

## UI Classes

**UI Classes** holds the element's classes, separated by spaces. A sheet selects them with `.class`.

## UI Preview Classes

**UI Preview Classes** holds classes the element has only while its document is open in the editor, separated by spaces. Use it to see a document as your code shows it. A panel your sheet hides until your code adds `open` is hidden on the canvas too, so give the panel's element the preview class `open` and it shows as it does in the game, open.

The game never has these classes, and a document you place this one in doesn't show them. Add it with **Add Component ▸ UI Preview Classes**. It's saved in the document, so everyone who opens it sees the same.

## Style Sheets

**Style Sheets** is on a document's top element: the sheets the document uses, in order. A later sheet's rules win. See [Style sheets](style-sheets.md).

## Material

To draw an element with your own shader, drop a UI material on its **Material** slot. Create the shader with **+ ▸ Shader ▸ UI** in a `shaders` folder (see [Shaders](../graphics/shaders.md) and [Elements drawn by a material](binding.md#elements-drawn-by-a-material)).

## Keys and a gamepad

The **UI** input map lets players use a document with keys or a gamepad. Turn it on for your menus with `input.Enable(Actions.Maps.UI)`. A modal document turns it on for you.

| Action | Default input | Does |
| --- | --- | --- |
| **Navigate** | Arrow keys, left stick, D-pad | Moves focus |
| **Submit** | Enter, South | Presses the focused element |
| **Cancel** | Escape, East | Calls `OnCancel()` in a modal document |

With the map off, Tab still moves focus, and a focused control hears its own keys: Enter or Space presses a button, turns a toggle or opens a dropdown, and the arrows move a slider and change a dropdown's pick. In an open list, the arrows move, Enter picks and Escape closes it. A held arrow keeps going.

Focus moves in the direction pressed. To set the directions yourself:

1. Select the document in the Project panel.
2. In the Inspector, expand an element under **Navigation**.
3. Set **Up**, **Down**, **Left** and **Right**.
4. Tick **Focus First** on the element that gets focus first.

The Inspector stores these as the **UI Navigation** and **UI Focus First** components. A direction keeps its element when you rename it, and two elements with the same name stay apart.

## Documents in a scene

### UI Document

A **UI Document** shows a document while the game runs. Add one with **UI ▸ UI Document** in the Hierarchy's **+** menu.

| Property | Description |
| --- | --- |
| **Document** | The `.ui` file to show. |
| **Sort Order** | Higher orders draw on top. |
| **Modal** | Holds the game while shown, like a pause menu. |

A modal document keeps focus inside it, turns off the game's input maps, and calls `OnCancel()` on **Cancel**.

Documents are laid out for the reference resolution, 1920 × 1080 by default, and scaled to the screen. Set it in **Edit ▸ Project Settings ▸ UI**.

### UI Panel

A **UI Panel** shows its UI Document on a quad in the world, such as a sign or a terminal.

| Property | Description |
| --- | --- |
| **Size** | Width and height in world units. |
| **Pixels Per Unit** | Document pixels per world unit, which sets sharpness. |
| **Always On Top** | Draws over everything. |
| **Flat** | Draws flat for a 2D camera, like a sprite. |

### UI Follow

A **UI Follow** moves the document's top element to a point on its entity each frame, such as a health bar over a character.

| Property | Description |
| --- | --- |
| **Offset** | The point to follow, in world units from the entity. |
| **Pivot** | The point of the element placed there. The default is its bottom middle. |

## Animate elements

An **Animator** on an element plays clips that animate it and its children. In the Animation window, **Create** makes a clip for an element of the open document. See [UI elements](../animation/clips.md#ui-elements).

## In the Scripting API

- [UiView](../../api/abyss.core.uiview.md) and [UiElement](../../api/abyss.core.uielement.md): a document's class, and one of its elements.
- [GameUi](../../api/abyss.core.gameui.md): the documents a game shows, opened and closed from code.
- [UiTyping](../../api/abyss.core.uityping.md): the field being typed into, for a keyboard of your own.
- [UiSettings](../../api/abyss.core.uisettings.md): the theme and the reference resolution.

## See also

- [Style sheets](style-sheets.md)
- [UI from code](binding.md)
- [Text in a UI document](../localization/strings.md#text-in-a-ui-document)
- [Input actions](../input/actions.md)
