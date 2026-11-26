# Style sheets

Style sheets set how the elements of a UI document look and are laid out. They're CSS files, read by bevy_flair.

## Create a sheet

1. In the Project panel, choose **+ ▸ Style Sheet**.
2. Name it. It starts with example rules.

```css
.button {
    background-color: #f2c14e;
    transition: background-color 0.15s;
}

.button:hover { background-color: #ffd56e; }
```

A document lists its sheets in its Inspector (see [The document's Inspector](documents.md#the-documents-inspector)). When you save a sheet, every document it styles updates, in a running game too.

The **theme** styles every document before its own sheets. Use it for the colors and fonts your whole game shares. Set it in **Edit ▸ Project Settings… ▸ UI ▸ Theme**. A later sheet in the list wins when rules are equally specific, and a [value set over a rule](#a-value-set-over-a-rule) wins over every sheet.

## Selectors

| Selector | Selects |
| --- | --- |
| `button`, `text`, `label`, `span` | Elements of that kind |
| `.name` | Elements with that class (see [UI Classes](documents.md#ui-classes)) |
| `#Name` | Elements with that name in the Hierarchy, such as `#Main\ Menu` |
| `:root` | A document's top element |
| `.a .b`, `.a > .b` | An element inside another, or directly under it |
| `:hover`, `:active`, `:focus`, `:checked` | An element in that state |
| `:focus-visible` | An element that a key or stick moved focus to, for focus rings |
| `:disabled` | An element with Bevy's `InteractionDisabled` marker |

The engine adds classes as state changes. Every document's top element has `touch` on a touch screen and `rtl` in a right-to-left language. A [dropdown](documents.md#ui-dropdown) has `open` while its list is open. So `.touch .button { padding: 16px 28px; }` makes buttons bigger for fingers.

You can nest rules, group them in `@media`, and bring in another sheet with `@import`.

## Properties

Rules use CSS property names. Lengths are in `px`, `%`, `vw`, `vh`, `vmin`, `vmax` or `auto`, and `calc()` works.

| Group | Properties |
| --- | --- |
| Layout | `display`, `flex-direction`, `justify-content`, `width`, `margin`, `padding`, `gap` |
| Border | `border`, `border-radius`, `outline` |
| Fill | `background-color`, gradients, shadows |
| Text | `color`, `font-size`, `font-family`, `text-align` |
| Transform | `translate`, `scale`, `rotate`, `transform-origin` |
| Visibility | `opacity`, `visibility` |
| Motion | `transition`, `animation` with `@keyframes` |
| Scrollbar | `scrollbar-color`, `scrollbar-width` |

A scrollbar's color is its thumb's, then its track's. Its width is `auto` (6 pixels), `thin` (4), `none`, or a length:

```css
.dropdown-list {
    scrollbar-color: #1b1f2b66 transparent;
    scrollbar-width: thin;
}
```

`left` and `right` don't swap for right-to-left languages. Use logical properties such as `margin-inline-start` (see [Right-to-left languages](../localization/formats.md#right-to-left-languages)).

### Motion

To animate your interface, change a class from code (see [Classes](binding.md#classes)) and let the sheet's transitions animate the change. `transition: all` doesn't work, so name each property.

```css
.panel {
    opacity: 0;
    visibility: hidden;
    transition: opacity 0.2s, visibility 0.2s;
}

.panel.open {
    opacity: 1;
    visibility: visible;
}
```

An element at `opacity: 0` can still be clicked, so hide it with `visibility` too. `visibility` turns `hidden` at the end of its transition, so the panel fades before it hides. A child set to `visible` shows inside a hidden parent, so give the panel's parts `visibility: inherit`.

Timing functions are `linear`, `ease`, `ease-in`, `ease-out`, `ease-in-out`, `cubic-bezier()`, `steps()` and `linear()`.

### Variables

Declare a variable with `--accent: #f2c14e;` and use it with `var(--accent)`. Variables in a `:root` rule work for every element of the document. `var()` doesn't take a fallback. With one, as in `var(--accent, red)`, the property is dropped.

### The safe area

On a phone, the notch, the camera cutout, rounded corners and the home bar cover parts of the screen. Keep text and buttons inside the **safe area** with `env(safe-area-inset-top)` and the other sides, or the variables `--safe-area-inset-top` and so on. They're in document pixels, and 0 on a desktop. On Android they cover the camera cutout, and the system bars when the game isn't fullscreen. In a browser they're what the page reports, which the page templates allow with `viewport-fit=cover`. Code reads the safe area from `World.Display.SafeArea`.

```css
.hud { padding-top: env(safe-area-inset-top); }
```

### Fonts

To use your own font:

1. Put its `.ttf` or `.otf` file in your assets.
2. Name it in an `@font-face` rule by its path (see [Paths in a sheet](#paths-in-a-sheet)).
3. Use its `font-family`.

```css
@font-face { font-family: "Bytesized"; src: url("/fonts/Bytesized/Bytesized-Regular.ttf"); }

* { font-family: "Bytesized"; }
```

A font set in the theme applies to every document. For a pixel font, `-bevy-font-smooth: none` draws letters with hard edges.

### Images

Set an element's image with `background-image`, `background` or `-bevy-image`, such as `background-image: url("panel.png")`. A [localized image](../localization/assets.md) shows the file for the current language.

### Paths in a sheet

A path is relative to the sheet's folder, or to your assets folder when it starts with a slash. In `ui/menu.css`, `panel.png` and `/ui/panel.png` both mean `ui/panel.png`. Another package's files take its full name, such as `acme.demo://ui/frame.png`.

## The Style Sheets panel

The **Style Sheets** panel lists the rules of the open document's sheets and the theme, or of the sheet selected in the Project panel. Open it from **Window ▸ Style Sheets**. A rule bevy_flair can't read is faint, and is skipped.

To add a rule:

1. Type a selector in **Add new selector...**. The box suggests selectors for the element selected on the canvas.
2. Press Enter.

Click a rule to edit it in the Inspector, or drag it to move it. Edit `@import`, `@media` conditions and `@keyframes` in the file.

## A rule in the Inspector

A property the rule sets has a violet bar. Change a value to write it into the rule. Right-click a row for **Unset**, **Use Variable** or **Remove Variable**. To add a variable, type its name and value in the last row of **Variables** and click **+**.

## Rules in an element's Inspector

A violet dot in an element's Inspector marks each value a sheet sets. Click the dot to select the rule, or Ctrl+click it to open the rule in your code editor. **From Style Sheets**, at the end, lists what the sheets set that has no row of its own.

## A value set over a rule

Change a value that a rule sets, and your value overrides the rule for that element. The dot becomes a ring. Click the ring for **Revert to Rule** or **Go to the Rule**.

## In the Scripting API

- [StyleSheetFiles](../../api/abyss.core.stylesheetfiles.md): a `.css` file.
- [FontFiles](../../api/abyss.core.fontfiles.md): the fonts a sheet names.
- [UiSettings](../../api/abyss.core.uisettings.md): the theme, in `settings/ui.json`.
- [UiElement](../../api/abyss.core.uielement.md): an element's classes, changed from code.

## See also

- [UI documents and controls](documents.md)
- [UI from code](binding.md)
- [Right-to-left languages](../localization/formats.md#right-to-left-languages)
