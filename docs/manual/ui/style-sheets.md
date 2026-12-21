# Style sheets

Style sheets set how the elements of a UI document look and are laid out. They're CSS files, read by bevy_flair.

## Create a sheet

1. In the Project panel, choose **+ ▸ UI ▸ Style Sheet**.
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
| Text | `color`, `font-size`, `font-family`, `text-align`, and the engine's [text effects and typewriter](rich-text.md#properties) |
| Transform | `translate`, `scale`, `rotate`, `transform-origin` |
| Visibility | `opacity`, `visibility` |
| Behind | `backdrop-filter` |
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

### Frosted and liquid glass

`backdrop-filter` changes what the game shows behind an element: a menu over the level frosted, or a tab bar of liquid glass. It takes these functions, each once, in any order:

| Function | What it does |
| --- | --- |
| `blur(16px)` | Blurs what's behind, as far as a browser's `blur()` of the same length. More pixels, more frost. |
| `saturate(180%)` | Makes it more colorful, or less below 100%. A number such as `1.8` works too. |
| `brightness(80%)` | Darkens it below 100%, brightens it above. |
| `liquid(20px)` | Liquid glass: a rim this wide bends the picture like the rounded edge of a slab of glass, splits its colors at the edge and catches the light. |

The element's own `background-color` is the tint, drawn over the filtered picture, so give it some transparency. `backdrop-filter: none` turns the filter off.

```css
.pause-menu {
    backdrop-filter: blur(16px) saturate(180%);
    background-color: #ffffff30;
    border-radius: 18px;
}

.tab-bar {
    backdrop-filter: liquid(24px) blur(1px);
    background-color: #ffffff14;
    border-radius: 999px;
}
```

Liquid glass with little blur is nearly clear; add `blur()` to frost it. To animate it, give the element a starting value such as `blur(0px)` and a `transition: backdrop-filter 0.3s`, or tween it from code with `Fields.BackdropFilter.Blur` and `Fields.BackdropFilter.Liquid` (see [Tweens](../animation/tweens.md)).

### What glass shows

Glass shows everything behind it, as on the web: the scene and the UI under it, so a glass switch knob bends the track it slides on. Glass over the scene alone costs one copy of the screen a frame, however many elements share it. Glass with UI under it also copies the area it covers, and only where UI is drawn under it. Glass elements side by side over one panel share a copy.

To make an element cheaper, show the scene alone and cover the UI under it:

```css
.dock {
    backdrop-filter: liquid(24px) blur(1px);
    -abyss-backdrop-source: scene;
}
```

`-abyss-backdrop-source` is `all` or `scene`. To turn the UI under glass off for the whole game, set **Glass Shows** to **Scene Only** in **Player** (see [Building a game](../getting-started/build.md)). A build profile can override it, for example for phones. Code can switch it as the game runs, from a quality setting of its own, with `World.SetUiGlass(false)`.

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

A turn is kept as an angle, and `rotate: 360deg` is the same as `0deg`. So to spin something all the way round, give `@keyframes` a step every quarter turn:

```css
.spinner { animation: spin 1s linear infinite; }

@keyframes spin {
    0% { rotate: 0deg; }
    25% { rotate: 90deg; }
    50% { rotate: 180deg; }
    75% { rotate: 270deg; }
    100% { rotate: 360deg; }
}
```

### Variables

Declare a variable with `--accent: #f2c14e;` and use it with `var(--accent)`. Variables in a `:root` rule work for every element of the document. `var()` doesn't take a fallback. With one, as in `var(--accent, red)`, the property is dropped.

### The safe area

On a phone, the notch, the camera cutout, rounded corners and the home bar cover parts of the screen. Keep text and buttons inside the **safe area** with `env(safe-area-inset-top)` and the other sides, or the variables `--safe-area-inset-top` and so on. They're in document pixels, and 0 on a desktop. On Android they cover the camera cutout, and the system bars when the game isn't fullscreen. In a browser they're what the page reports, which the page templates allow with `viewport-fit=cover`. Code reads the safe area from `World.Display.SafeArea`.

A view the game puts over part of the screen, such as an ad banner, grows the safe area by what it covers, so UI kept in it stays clear of the banner too. `World.Display.DeviceSafeArea` is the device's alone. Code that puts its own view over the game tells what it covers with `World.Display.SetCovered("name", covered)`, in logical pixels in from each edge, and `SafeArea.None` once the view is gone.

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

A bitmap font, BMFont's `.fnt` and its pages, needs the **Bitmap Fonts** package, which imports it into a font. Then name the `.fnt` itself: `src: url("/fonts/Titans.fnt")`. Its white letters take the text's `color`, and its colored ones, such as gamepad icons, keep their own.

To set a text's font from code, make the font file addressable and pass its key: `line.SetFont(Addresses.Fonts.Titans);`. It is drawn over the element's sheets, as an image set from code is.

### Images

Set an element's image with `background-image`, `background` or `-bevy-image`, such as `background-image: url("panel.png")`. A [localized image](../localization/assets.md) shows the file for the current language.

### Sounds

A sheet can give an element sounds. Name each sound once in an `@sound` rule, then use the name in a rule:

```css
@sound hover { src: url("/audio/ui/hover.ogg"); volume: 0.4; bus: "UI"; }
@sound tap { src: url("/audio/ui/tap-1.ogg"), url("/audio/ui/tap-2.ogg"); bus: "UI"; }

button:hover { sound-enter: hover; }
button:active { sound-enter: tap; }
.toggle:checked { sound-enter: url("/audio/ui/on.ogg"); sound-leave: url("/audio/ui/off.ogg"); }
```

| Property | Plays |
|---|---|
| `sound-enter` | When the element takes the rule's state or class, such as `:hover`, `:active`, `:checked` or `.low` |
| `sound-leave` | When the element loses that state or class |
| `sound-change` | When the player moves a slider past a step, or picks a dropdown option |
| `sound-submit` | When the player presses Enter in a text or number field |

- `src` takes one file or several. With several, one is picked at random each time.
- `volume` goes from 0 to 1, or 0% to 100%. `bus` names a bus of the [mixer](../audio/mixer.md). Without one, the sound plays on Master.
- A property can also name a file with `url()`, played at full volume on Master. `none` plays nothing.
- When a document opens, only its top element plays its `sound-enter`. Its `sound-leave` plays when the document is hidden. Use them for a menu's open and close sounds.
- A slider ticks a few times a second at most, however fast it's dragged.
- A key or a gamepad button that presses a button, toggle or dropdown gives it `:active` for a moment, so `:active` sounds play for every input.
- A disabled control is `:active` while it's pressed, so `button:disabled:active` can play a refusal sound. To keep the pressed look off disabled buttons, write `button:active:not(:disabled)`.
- Sounds play only while the game plays. A slider or dropdown changed by code plays nothing, but a class that code changes does.
- Every file a sheet's sounds name loads as soon as the game reads the sheet, so even the first hover plays at once.
- `@sound` rules reach documents the way fonts do. The theme's work for every document, a document's sheet can replace one with the same name, and `@import` brings in another sheet's.
- A name that no `@sound` gives plays nothing. The Inspector and the log say so.

### Paths in a sheet

A path is relative to the sheet's folder, or to your assets folder when it starts with a slash. In `ui/menu.css`, `panel.png` and `/ui/panel.png` both mean `ui/panel.png`. Another package's files take its full name, such as `acme.demo://ui/frame.png`.

## The Style Sheets panel

The **Style Sheets** panel lists the rules of the open document's sheets and the theme, or of the sheet selected in the Project panel. Open it from **Window ▸ Style Sheets**. A rule bevy_flair can't read is faint, and is skipped.

To add a rule:

1. Type a selector in **Add new selector...**. The box suggests selectors for the element selected on the canvas.
2. Press Enter.

Click a rule to edit it in the Inspector, or drag it to move it. Edit `@import`, `@media` conditions, `@keyframes` and `@sound` in the file.

## A rule in the Inspector

A property the rule sets has a violet bar. Change a value to write it into the rule. Right-click a row for **Unset**, **Use Variable** or **Remove Variable**. To add a variable, type its name and value in the last row of **Variables** and click **+**. A row of the **Sound** group picks a sound the sheets name or one of your sound files.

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
