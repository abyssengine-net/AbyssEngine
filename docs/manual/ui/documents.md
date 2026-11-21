# UI documents and controls

A UI document holds a menu, a HUD or another screen of your interface. You build it from controls in the editor, style it with style sheets, and show it from a scene or from code.

## What a document is

A UI document is a `.ui` file in your assets, in the same format as scenes and prefabs (see [Scenes and prefabs](../concepts/scenes-and-prefabs.md)). Its elements are entities with Bevy's UI components, such as `Node`, `Text` and `Button`. Layout works as on a web page, with flexbox, grid and block layout.

A document isn't part of any scene. A [UI Document](#ui-document) component shows it, or your code opens it. Style sheets set how its elements look (see [Style sheets](style-sheets.md)), and the build generates a C# class for it (see [UI from code](binding.md)).

## Make a document

In the Project panel, choose **+ ▸ UI Document**, or right-click a folder and choose **New UI Document**. It must be in `assets` or a folder inside it.

A new document has a full-screen column called **Screen**, with a **Title** and a **Play** button. A style sheet with the same name is created beside it and is renamed with it.

The class is named after the file: `main menu.ui` becomes `MainMenu`. Renaming the file renames the class, unless you renamed the class yourself.

## The document's Inspector

Select a `.ui` file in the Project panel to see it in the Inspector.

| Property | Description |
| --- | --- |
| **Class** | The generated class. Renaming it here renames it in your script too. |
| **Elements** | Each named element, as the class names it. |
| **Style Sheets** | The sheets that style the document, in order. Drag to reorder, × removes, the slot below adds. |
| **Classes** | Each element's classes, separated by spaces. |
| **Navigation** | Where keys and a gamepad move focus. See [Keys and a gamepad](#keys-and-a-gamepad). |

Below these are the handlers your script can implement, such as `partial void OnPlayClicked()`. **Create Script** writes your half of the class into `scripts`. **Open Script** opens it.

While the document is open for editing, make changes there instead.

## Edit a document

Double-click a document in the Project panel. The scene is set aside with its changes and undo history, as for a prefab. The **Hierarchy** lists the document's elements, the **Scene** panel shows it on a canvas, and the **Style Sheets** panel opens behind the Hierarchy. A bar at the top of the Hierarchy takes you back to the scene.

Ctrl+S saves the document. To open a document from the command line, start the editor with `--document <path>`.

You can edit a document during Play. When you save it, the running game reloads it.

### The canvas

The row at the top of the Scene panel sets the screen size to lay out at: **Reference** (the reference resolution), **Game panel**, a common screen or device, or **Typed**. It doesn't change the document.

| Action | Result |
| --- | --- |
| Click | Selects the element. Click again to select the one beneath. |
| Shift+click, Ctrl+click | Adds to or removes from the selection |
| Drag an element | Moves it. A line shows where an element in a layout will go. |
| Drag the handles | Resizes the selection |
| Escape while dragging | Cancels |
| Double-click text | Edits it in place |
| Mouse wheel | Zooms |
| Middle or right drag, Alt+drag | Pans |
| F | Frames the screen |

**:hover**, **:focus**, **:active** and **:checked** on the row hold the selected element in that state, so you see what its sheets do. **.open** holds a [dropdown](#ui-dropdown) open. **Phone** shows the document as on a touch screen, with the class `touch` on its top element.

## Controls

While a document is open, the Hierarchy's **+** and right-click menus list **UI** controls. Each comes with its parts, and each part has a class the project theme styles.

| Control | Parts | Classes |
| --- | --- | --- |
| **Panel** | A [Node](#node) column with padding and a gap | `panel` |
| **Text** | A line of [Text](#text) | `text` |
| **Image** | A 128-pixel square for an image | `image` |
| **Button** | A [Button](#button) with a **Label** | `button`, `button-label` |
| **Toggle** | A [Checkbox](#checkbox) row with a **Box** and a **Label** | `toggle`, `toggle-box`, `toggle-label` |
| **Slider** | A [Slider](#slider) with a **Rail**, and a **Handle** in a **Track** | `slider`, `slider-rail`, `slider-handle` |
| **Dropdown** | A [UI Dropdown](#ui-dropdown) with a **Label**, an **Arrow** and a **List** of three options | `dropdown`, `dropdown-label`, `dropdown-arrow`, `dropdown-list`, `dropdown-option` |
| **Scroll View** | A vertical [Scroll Area](#scroll-area) with an **Item** | `scroll-view`, `scroll-item` |
| **Text Field** | A [UI Text Field](#ui-text-field) | `text-field` |

The first control of each kind adds its rules to the project theme, so every document's controls look alike. If the project has no theme, `ui/theme.css` is created and set as the theme.

**Create Empty** makes an **Element**, a Node with nothing else. With nothing selected, new elements go under the top element. An image dragged from the Project panel makes an image element at the image's size.

### Templates: a document inside a document

Drag a `.ui` file onto the Hierarchy or canvas to place it as a **template**, as you place a prefab in a scene. Its rows are teal.

Changes to one instance, such as its text, classes or a control's value, stay on that instance. Everything else follows the template, so saving the template updates every instance, in a running game too. A document can't contain itself. Each instance gets its own object of the template's class (see [Templates](binding.md#templates)).

## Node

**Node** is an element's layout. The Inspector groups it:

| Group | Contents |
| --- | --- |
| **Display** | **Display** (Flex, Grid, Block or None), **Box Sizing**, **Overflow X**, **Overflow Y**, **Clip Margin**, **Scrollbar Width**, **Inline Direction** |
| **Position** | **Position Type** (Relative or Absolute), **Left**, **Right**, **Top**, **Bottom** |
| **Flex** | **Basis**, **Shrink**, **Grow**, **Direction**, **Wrap**, **Gap** |
| **Align** | **Align Items**, **Justify Content**, **Align Self**, **Align Content** |
| **Size** | **Width**, **Height**, **Min - Max**, **Aspect Ratio** |
| **Background** | See [Background](#background) |
| **Margin & Padding** | **Margin**, **Padding** |
| **Border** | **Width**, corner **Radius**, **Color**, gradients |
| **Grid** | **Auto Flow**, **Justify Items**, **Justify Self**, the element's row and column |
| **Other** | Any property the groups don't cover |

A length has its unit in the same box: **px**, **%**, **vw**, **vh**, **vmin**, **vmax** or **auto**. Four-sided values, such as **Margin**, show a dash when the sides differ. Expand them to set each side.

A violet dot marks a value a style sheet sets. See [Rules in an element's Inspector](style-sheets.md#rules-in-an-elements-inspector).

### Background

**Background** fills the element with layers you add with **+** and remove with **×**. They draw in this order:

| Layer | Description |
| --- | --- |
| **Color** | One color. |
| **Gradient** | **Linear** at an **Angle** (0 is up, clockwise), **Radial** from a **Center**, or **Conic** from a **Start**. **Mix In** sets the color space, Oklab by default. |
| **Image** | An image. **Mode** is **Stretch**, **Tile**, **9-Slice** or **Natural** (the element takes the image's size). **Tint**, **Flip**, **Box** and **Region** follow. |

Click a gradient's bar to add a stop. Drag a stop off the bar, or press Delete, to remove it.

**Border** has a **Color** and gradients too. A border shows only when its **Width** is more than 0.

## UI Transform

**UI Transform** moves, rotates and scales an element after layout, without moving other elements. It has **Translation**, **Rotation** (degrees, clockwise) and **Scale**. Animations and [UI Follow](#ui-follow) use it.

## UI Transform Origin

**UI Transform Origin** sets the point the [UI Transform](#ui-transform) rotates and scales around. Set its **Origin** to a side or a corner. The default is the center. In a style sheet it's `transform-origin` (see [Motion](style-sheets.md#motion)).

## UI Opacity

**UI Opacity** fades an element and its children, from **Opacity** 1 to 0. Nested opacities multiply. The element stays clickable at any opacity. In a style sheet it's `opacity`. In an animation clip it's **Opacity**.

## Text

**Text** is what an element says. Type it in the Inspector, or double-click it on the canvas. A sheet's `color` and font on an element apply to the text inside it, unless the text sets its own.

Text uses Roboto until a style sheet names another font. See [Fonts](style-sheets.md#fonts).

In a localized game, click **Localize** at the right of the **Text** row to translate it. See [Text in a UI document](../localization/strings.md#text-in-a-ui-document).

### Text Font

**Text Font** sets the font size, weight and style. Type a size with its unit.

### Text Color

**Text Color** is the color of the text.

### Text Layout

**Text Layout** sets **Justify**, the alignment, and **Linebreak**, where long lines break.

### Line Height

**Line Height** is the distance between lines, with its unit.

### Letter Spacing

**Letter Spacing** is the space between letters, with its unit.

## Button

A **Button** is clicked by the left mouse button, or by **Submit** (Enter or a gamepad's South button) while it has focus. Clicks on its icon or label count as the button. Your code hears the click, and the press when the mouse button goes down. See [Events](binding.md#events).

## Checkbox

A toggle is a **Checkbox**. A click anywhere on it turns it on or off, so put it on the row that holds the box and the label. While it's on, it has Bevy's `Checked` marker, which `:checked` selects. For example, `.toggle:checked > .toggle-box` styles the box.

## Slider

A **Slider** holds a value in a range. Drag the thumb, or press the track to jump there. The arrow keys step it while it has focus. **Track Click** sets what a press on the track does. **Orientation** sets horizontal or vertical. By default it's worked out from the slider's shape.

### Slider Value

**Slider Value** is the current value.

### Slider Range

**Slider Range** sets **Start** and **End**. The default is 0 to 1.

### Slider Step

**Slider Step** is how far one key press moves the slider. The default is 1, which crosses the whole default range. For a range of 0 to 1, a step of 0.1 gives ten steps.

### Slider Thumb

**Slider Thumb** marks the element that moves along the slider, the **Handle** in the Slider control. Put it in an element as long as the slider minus the thumb's width, like the control's **Track**, so the thumb stops at the end.

## Scroll Area

A **Scroll Area** scrolls its content with the mouse wheel. Its Node's **Overflow Y** or **Overflow X** is **Scroll**. When keys or a gamepad move focus inside it, it scrolls to show the focused element.

## UI Text Field

A **UI Text Field** takes typed text.

| Property | Description |
| --- | --- |
| **Value** | The starting text. |
| **Max Characters** | The most characters it takes. 0 means no limit. |

When keys or a gamepad focus the field, its text is selected, so typing replaces it. **Submit** submits it.

## UI Dropdown

A **UI Dropdown** shows the selected option and opens a list to pick another. Its parts are elements you can style:

- **UI Dropdown Label** shows the selected option's text.
- **UI Dropdown List** is the list that opens.
- **UI Dropdown Option** marks each option, in order. An option's text is its own Text or the first text inside it, so you can localize each one.

| Property | Description |
| --- | --- |
| **Picked** | The selected option. Code reads it as an index from 0. |
| **Opens** | Where the list opens. **Under the Field** opens it below the dropdown, or above if there's no room. **Centered** opens it in the middle of the screen over a backdrop. **Auto** centers it on touch screens and opens it under the field elsewhere. |

The list draws over everything, and a scroll view doesn't clip it. For a long list, give it a `max-height` and a scrolling overflow.

Click an option to pick it. Click elsewhere to close the list without a change. With keys or a gamepad, **Submit** opens the list, Up and Down move, **Submit** picks and **Cancel** closes. While the list is closed, Left and Right pick the previous or next option.

While open, the dropdown has the class `open` and its list has `under` or `centered`. The backdrop has `dropdown-backdrop`. The selected option is `:checked`, and the one the keys are on is `:focus-visible`:

```css
.dropdown.open .dropdown-arrow { rotate: 180deg; }
.dropdown-list.centered { width: 80vw; max-width: 600px; max-height: 70vh; }
.dropdown-list.centered .dropdown-option { padding: 14px 16px; font-size: 22px; }
.dropdown-option:checked { font-weight: 600; }
.dropdown-backdrop { background-color: #05070e9e; }
```

To read the pick, set options or bind it from code, see [Dropdowns](binding.md#dropdowns).

## UI Classes

**UI Classes** holds the element's classes, separated by spaces. A sheet selects them with `.class`. To change them from code, see [Classes](binding.md#classes).

## Style Sheets

**Style Sheets** is on a document's top element. It's the list of sheets the document's Inspector shows, and a later sheet's rules win. On a template's top element, it adds sheets for that template's elements. See [Style sheets](style-sheets.md).

## Material

An element can be drawn by your own material, above its background and below its text. Drop a material on the **Material** slot, or on the element in the canvas. The list shows only UI materials.

A UI material runs a **UI Shader**. Create one in a `shaders` folder with **+ ▸ UI Shader** in the Project panel (see [Shaders](../graphics/shaders.md)). Its fragment stage takes Bevy's `UiVertexOutput`, with the pixel's position, the element's size and its corners. The new shader fills the element from the left as far as its `fill` value. To set it from code, see [Elements drawn by a material](binding.md#elements-drawn-by-a-material).

## Keys and a gamepad

The **UI** input map lets players use a document with keys or a gamepad (see [Input actions](../input/actions.md)).

| Action | Default input | Does |
| --- | --- | --- |
| **Navigate** | Arrow keys, left stick, D-pad | Moves focus in that direction. Repeats while held. |
| **Submit** | Enter, South | Presses the focused element. |
| **Cancel** | Escape, East | Calls `OnCancel()` in a modal document's class. See [Modal documents](#modal-documents). |

Tab moves through the elements in order. Buttons, toggles, sliders and text fields can take focus. A sheet's `:focus-visible` draws a focus ring.

In the default actions, the UI map is off when the game starts. Turn it on for your menus with `input.Enable(Actions.Maps.UI)`. A modal document turns it on for you.

Navigate guesses each direction from where elements are drawn. To set it yourself:

1. Select the document in the Project panel.
2. In the Inspector, expand an element's row under **Navigation**.
3. Set **Up**, **Down**, **Left** and **Right** to other elements, or to **Automatic**.
4. Tick **Focus First** on the element that gets focus first.

### UI Navigation

**UI Navigation** stores an element's **Up**, **Down**, **Left** and **Right** targets by name. An empty direction is automatic. The document's Inspector writes it.

### UI Focus First

**UI Focus First** marks the element that gets focus when the document is shown. A document has one.

## Documents in a scene

### UI Document

A **UI Document** shows a document while the game runs. Create one with **UI ▸ UI Document** in the Hierarchy's **+** menu, or with **Add Component**.

| Property | Description |
| --- | --- |
| **Document** | The `.ui` file to show. |
| **Sort Order** | Higher orders draw on top of lower ones from the same camera. |
| **Modal** | Holds the game while shown. See [Modal documents](#modal-documents). |

On a camera, that camera draws the document. Otherwise, the game camera with the highest order draws it.

Outside Play, the Game panel shows a preview with no code running. During Play, its class runs and its controls work. Only the left mouse button presses elements.

During Play, **Show the Game's Interface** in the Hierarchy's right-click menu lists every document the game shows.

### Modal documents

A document with **Modal** ticked holds the game, like a pause menu:

- Focus stays inside it, and nothing under it can be clicked.
- The game's input maps are off and the UI map is on until it closes.
- Its **Focus First** element, or else its first focusable element, gets focus.
- **Cancel** calls `OnCancel()` in its class.

### The screen documents are laid out for

Documents are laid out for the **reference resolution** and scaled to the screen. Set it in **Edit ▸ Project Settings… ▸ UI**. The settings are saved in `settings/ui.json`.

| Property | Description |
| --- | --- |
| **Theme** | The style sheet below every document's own sheets. See [The theme](style-sheets.md#the-theme). |
| **Reference Resolution** | The layout size in pixels. The default is 1920 × 1080. |
| **Scale With Screen** | Scales documents with the screen. When off, they draw at the window's scale. |
| **Match** | Whether the scale follows the width (0) or the height (1, the default). |

To change it while the game runs:

```csharp
world.SetUiReference(1280, 720, matchHeight: 0.5f);   // halfway between matching width and height
```

### UI Panel

A **UI Panel** shows its entity's UI Document on a quad in the world, such as a sign or a terminal. Create one with **UI ▸ UI Panel** in the Hierarchy's **+** menu. It adds a UI Document too.

| Property | Description |
| --- | --- |
| **Size** | Width and height in world units. The default is 1.6 × 0.9. |
| **Pixels Per Unit** | Document pixels per world unit, which sets sharpness. The default is 400. |
| **Always On Top** | Draws over everything, and can be used through objects in front of it. |
| **Flat** | Draws flat in the XY plane for a 2D camera, like a sprite. |

The panel faces along the entity's Z axis. Its texture is at most 4096 pixels each way. The header shows its size.

The mouse works a panel as it works the screen, unless a visible screen element is under the cursor.

Keys and a gamepad work the panel at the center of the screen, or the one closest to it. **Submit** with nothing focused **engages** it: the UI map turns on, the game's maps turn off, and focus stays in the panel until **Cancel**. If your UI map is off, engage a panel from code (see [Panels in the world](binding.md#panels-in-the-world)).

### UI Follow

A **UI Follow** beside a UI Document moves the document's top element to a point on its entity each frame, such as a health bar over a character. Add it with **Add Component**.

| Property | Description |
| --- | --- |
| **Offset** | The point to follow, in world units from the entity. (0, 2, 0) is two units up. |
| **Pivot** | The point of the element placed there, as fractions of its size from its top-left. The default (0.5, 1) is its bottom middle. |

When the point is behind the camera, or the entity is hidden, the element moves off the screen.

## Animate elements

An **Animator** on an element plays clips that animate it and its children: the UI Transform, colors, and Node lengths. When a clip stops, the values go back to what the sheets say. Tick **Unscaled Time** so a pause menu animates while the game is paused.

In the Animation window, **Create** makes a clip for an element of the open document, and **Record** keys your changes. See [UI elements](../animation/clips.md#ui-elements).

## In a built game

A build includes every UI document of your game and its packages, because code can open any of them. Each goes in the main pack, or in its group's pack if it's addressable (see [Packs](../concepts/assets.md#packs)). The theme goes in the main pack.

## Notes

- A key held while a modal document opens doesn't count until it's released, so the key that opens a menu doesn't press anything in it.
- A control keeps the keys it uses. The arrows move a focused slider, and a text field takes every key.
- A mesh material on an element draws it magenta, and the log says why. Use a UI shader.

## In the Scripting API

- [UiView](../../api/abyss.core.uiview.md) and [UiElement](../../api/abyss.core.uielement.md): a document's class, and one of its elements.
- [GameUi](../../api/abyss.core.gameui.md): the documents a game shows, opened and closed from code.
- [UiSettings](../../api/abyss.core.uisettings.md): the theme and the reference resolution, `settings/ui.json`.
- [UiDocumentFiles](../../api/abyss.core.uidocumentfiles.md): a `.ui` file, read and written.

## See also

- [Style sheets](style-sheets.md)
- [UI from code](binding.md)
- [Text in a UI document](../localization/strings.md#text-in-a-ui-document)
- [Input actions](../input/actions.md)
