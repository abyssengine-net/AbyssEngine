# Style sheets

Style sheets set how the elements of a UI document look and are laid out. They're CSS files, read by bevy_flair.

## Create a sheet

A style sheet is a `.css` file in your assets. Create one with **+ ▸ Style Sheet** in the Project panel. It starts with example rules.

```css
.button {
    border-radius: 10px;
    background-color: #f2c14e;
    transition: background-color 0.15s;
}

.button:hover {
    background-color: #ffd56e;
}

.low {
    color: #e0574a;
}
```

A document lists its sheets in its Inspector (see [The document's Inspector](documents.md#the-documents-inspector)). When you save a sheet, every document it styles updates, in a running game too.

### The theme

The **theme** styles every document, below each document's own sheets. Use it for the colors and fonts your whole game shares. Set it in **Edit ▸ Project Settings… ▸ UI ▸ Theme**. The first control of each kind you add puts its rules in the theme, and creates `ui/theme.css` if there's no theme (see [Controls](documents.md#controls)).

### The order sheets apply in

From lowest to highest:

1. The element's own values in the document.
2. The theme.
3. The document's sheets, in list order. A later sheet wins when rules are equally specific.
4. Values set over the sheets: an Inspector value set over a rule (see [A value set over a rule](#a-value-set-over-a-rule)), and an image or position your code sets.

When a rule stops applying, the element's own value comes back. A button lit by `:hover` returns to its color when the pointer leaves.

## Selectors

| Selector | Selects |
| --- | --- |
| `button`, `text`, `label`, `span` | Elements of that kind |
| `.name` | Elements with that class (see [UI Classes](documents.md#ui-classes)) |
| `#Name` | Elements with that name in the Hierarchy. Escape a space with a backslash: `#Main\ Menu` |
| `:root` | A document's top element |
| `.a .b`, `.a > .b` | An element inside another, or directly under it |

| State | Applies while |
| --- | --- |
| `:hover` | The pointer is over the element |
| `:active` | It's pressed |
| `:focus` | It has focus |
| `:focus-visible` | It has focus that a key or stick moved there. Use it for focus rings. |
| `:checked` | A toggle is on |
| `:disabled` | It has Bevy's `InteractionDisabled` marker. A disabled button can't be pressed. |

The engine adds these classes as state changes:

| Class | On | While |
| --- | --- | --- |
| `touch` | Every document's top element | The game runs on a phone, a tablet, or a browser on a touch screen. Code can override it with `World.Ui.Touch`. |
| `rtl` | Every document's top element | The language reads right to left. See [Right-to-left languages](../localization/formats.md#right-to-left-languages). |
| `open` | A [dropdown](documents.md#ui-dropdown) | Its list is open |
| `under`, `centered` | A dropdown's list | It's open under the dropdown, or in the middle of the screen |
| `dropdown-backdrop` | The backdrop behind a centered list | Always |

For example, `.touch .button { padding: 16px 28px; }` makes buttons bigger for fingers. `HasClass` sees these classes, but code can't add or remove them.

You can nest rules and group them in `@media`. `@import` brings in another sheet by its [path](#paths-in-a-sheet).

`left` and `right` don't swap for right-to-left languages. Use logical properties such as `margin-inline-start` for that (see [Right-to-left languages](../localization/formats.md#right-to-left-languages)).

## Properties

Rules use CSS property names:

- Layout: `display`, `flex-direction`, `justify-content`, `width`, `margin`, `padding`, `gap`
- Border: `border`, `border-radius`, `outline`
- Fill: `background-color`, gradients, shadows
- Text: `color`, `font-size`, `font-family`, `text-align`
- Transform: `translate`, `scale`, `rotate`, `transform-origin`
- `opacity` and `visibility`

Lengths are in `px`, `%`, `vw`, `vh`, `vmin`, `vmax` or `auto`, and `calc()` works.

A **transition** animates a property to its new value. Name each property, as in `transition: background-color 0.15s, border-radius 0.15s`, because `transition: all` doesn't work. Rules can also play `@keyframes`.

### Motion

To animate your interface, change a class from code (see [Classes](binding.md#classes)) and let the sheet's transitions animate the change.

- `opacity` fades an element and everything inside it, from `1` to `0`. Nested opacities multiply. An element at `0` can still be clicked, so hide it with `visibility` too.
- `visibility` turns `hidden` at the end of its transition and `visible` at the start, so a closing panel plays its transition before it hides. A hidden element can't be clicked or focused. As in CSS, a child set to `visible` shows inside a hidden parent, so use `inherit` for parts that hide with their panel.
- `transform-origin` is the point `scale` and `rotate` work around. It's `center` by default, or a side (`top`), a corner (`top right`), or lengths from the left and top (`12px 50%`).

A panel that opens and closes:

```css
.panel {
    opacity: 0;
    scale: 0.9;
    visibility: hidden;
    transition: opacity 0.2s, scale 0.25s cubic-bezier(0.34, 1.56, 0.64, 1), visibility 0.25s;
}

.panel.open {
    opacity: 1;
    scale: 1;
    visibility: visible;
}
```

Buttons that come in one after another. `backwards` holds each at its start while it waits, and hover transitions still work after it plays:

```css
@keyframes rise {
    from { opacity: 0; translate: 0 24px; }
}

.menu .button { animation: rise 0.4s ease-out backwards; }
.menu .button:nth-child(2) { animation-delay: 0.08s; }
.menu .button:nth-child(3) { animation-delay: 0.16s; }
```

Timing functions are `linear`, `ease`, `ease-in`, `ease-out`, `ease-in-out`, `cubic-bezier()`, `steps()` and `linear()`. A `cubic-bezier()` value past 1 overshoots.

### Variables

Declare a variable in a rule with `--name: value;` and use it with `var(--name)`. Variables in a `:root` rule work for every element of the document.

```css
:root {
    --accent: #f2c14e;
}

.button {
    background-color: var(--accent);
}
```

### The safe area

On a phone, the notch, rounded corners and home bar cover parts of the screen. Keep text and buttons inside the **safe area** with the variables `--safe-area-inset-top`, `--safe-area-inset-right`, `--safe-area-inset-bottom` and `--safe-area-inset-left`, in document pixels. `env(safe-area-inset-top)` and the other sides work too.

```css
.hud {
    padding-top: env(safe-area-inset-top);
    padding-left: var(--safe-area-inset-left);
    padding-right: var(--safe-area-inset-right);
}
```

The values update when the phone turns. On a desktop and on Android they're 0. Code reads the safe area, in screen points, from `World.Display.SafeArea`.

### Fonts

To use your own font:

1. Put its `.ttf` or `.otf` file in your assets.
2. Name it in an `@font-face` rule by its path (see [Paths in a sheet](#paths-in-a-sheet)).
3. Use its `font-family`.

```css
@font-face { font-family: "Bytesized"; src: url("/fonts/Bytesized/Bytesized-Regular.ttf"); }

* { font-family: "Bytesized"; }
```

A font set in the theme applies to every document. For a pixel font, `-bevy-font-smooth: none` draws letters and their `text-shadow` with hard edges. The default is `anti-aliased`.

```css
* { font-family: "Bytesized"; -bevy-font-smooth: none; }
```

Pixels stay even only when text is drawn at a whole multiple of the font's pixel size.

### Images

Set an element's image by its path with `background-image`, `background` or `-bevy-image`. In a sheet in `ui`:

```css
.panel { background-image: url("panel.png"); }
.flag { -bevy-image: url("/ui/flag.localized"); }
```

A build includes each image and font a packed sheet names. A [localized image](../localization/assets.md) shows the file for the current language.

### Paths in a sheet

A path is relative to the sheet's folder, or to your assets folder when it starts with a slash. In `ui/menu.css`, `panel.png` and `/ui/panel.png` both mean `ui/panel.png`, and `../fonts/Round.otf` means `fonts/Round.otf`. Another package's files take its full name, such as `acme.demo://ui/frame.png`.

## The Style Sheets panel

The **Style Sheets** panel lists the rules of the open document's sheets and the theme, or of the sheet selected in the Project panel. Open it from **Window ▸ Style Sheets**. It also opens when you open a document.

Rules are listed in file order under each sheet. A rule bevy_flair can't read is faint, and is skipped. Edit `@import`, `@media` conditions and `@keyframes` in the file.

- **Add a rule**: type a selector in **Add new selector...** and press Enter. The box suggests selectors for the element selected on the canvas.
- **Edit a rule**: click it to show it in the Inspector.
- **Move a rule**: drag it.
- Right-click a rule for **Rename**, **Duplicate**, **Delete** and **Open in Code Editor**.

With a document open, each rule shows how many elements it applies to, and the selected rule's elements are outlined on the canvas. Edits keep the rest of the file, comments included, and each is one Ctrl+Z step.

## A rule in the Inspector

Select a rule in the Style Sheets panel to edit it in the Inspector. **Open** opens it in your code editor. Below are all the properties a rule can set, in groups. A property the rule sets has a violet bar, and the rest are faint. Change a value to write it into the rule. An invalid value is refused, with the reason under it.

Right-click a row for **Unset**, which removes the property, **Use Variable**, or **Remove Variable**, which replaces a variable with its value.

### Variables in the Inspector

**Variables** comes first, with the rule's own variables and then the `:root` variables in use. Right-click one for **Remove**. To add one, type its name and value in the last row and click **+**.

## Rules in an element's Inspector

With a document open, a violet dot in an element's Inspector marks each value a sheet sets. Hover the name to see which rule sets it. Click the dot to select the rule in the Style Sheets panel, or Ctrl+click it to open the rule in your code editor.

**From Style Sheets**, at the end, lists what the sheets set that has no row of its own. To see the rules for a state, use the state buttons and **Phone** on the canvas row (see [Edit a document](documents.md#edit-a-document)).

## A value set over a rule

Change a value that a rule sets, and your value overrides the rule for that element, like a style attribute on a web page. The dot becomes a ring. Click the ring for **Revert to Rule** or **Go to the Rule**. Overrides are saved in the element's `UiInline` component.

## Notes

- `var()` doesn't take a fallback. With one, as in `var(--accent, red)`, the property is dropped.
- A rotation turns the shorter way. For exactly half a turn, it follows the angles: `45deg` to `225deg` turns clockwise.
- A sheet from before Bevy 0.20 named files from the assets folder without a slash. Those paths are now read from the sheet's folder, so `url("ui/panel.png")` in `ui/menu.css` means `ui/ui/panel.png`. Add a slash.

## In the Scripting API

- [StyleSheetFiles](../../api/abyss.core.stylesheetfiles.md): a `.css` file.
- [FontFiles](../../api/abyss.core.fontfiles.md): the fonts a sheet names.
- [UiSettings](../../api/abyss.core.uisettings.md): the theme, in `settings/ui.json`.
- [UiElement](../../api/abyss.core.uielement.md): an element's classes, changed from code.

## See also

- [UI documents and controls](documents.md)
- [UI from code](binding.md)
- [Right-to-left languages](../localization/formats.md#right-to-left-languages)
