# Rich text and text effects

A UI text can be formatted and animated by tags written in it, and a whole element's letters can move with a style property. Letters can wave, shake, run through colors, fade in and out, hop, swell or spin, have an outline or a glow, and a typewriter can reveal a line letter by letter.

```csharp
line.SetText("Careful. The <shake>whole pier</shake> is <wave>moving</wave>!");
```

## Tags

Write tags in the text, in the Inspector or a document, from code, or in a localized string. They aren't shown.

| Tag | Does |
| --- | --- |
| `<b>`, `<i>` | Bold, italic |
| `<u>`, `<s>` | Underline, strikethrough |
| `<size=24>`, `<size=150%>` | Size in pixels, or against the element's |
| `<color=#ff6040>` | Color, as a style sheet writes one: `#ff6040`, `orange`, `rgb(255 96 64)` |
| `<outline=#101018>`, `<glow=#ffc040>` | An outline or a glow around the letters inside (see [Outlines and glows](#outlines-and-glows)) |
| `<wave>`, `<shake>`, `<rainbow>`, `<fade>`, `<bounce>`, `<pop>`, `<spin>` | Move, size, turn or color the letters inside (see [Effects](#effects)) |
| `<pause=0.4>` | The typewriter waits 0.4 seconds here. It has no closing tag. |

- `<i>` uses the font's italic face. Where the font has none, as the engine's default font, the engine leans its letters instead. `font-style: italic` in a sheet does the same.
- Close a tag with its name, `</wave>`. Tags nest: `<b><wave>Hi</wave></b>` is bold and waving. A tag left open lasts to the end of the text.
- An effect tag can set its own speed and strength: `<wave speed=2 strength=6>`.
- Text that isn't a tag the engine knows is shown as written: `a < b`, `I <3 you`.
- Code and saved files see the text as it was written, tags included: `element.Text` returns `"The <shake>whole pier</shake>..."`.

### Text players type

A player's name or chat message mustn't be read as tags: a name written `<size=500>Bob` would fill the screen. Turn tags off for such an element in its sheet:

```css
.player-name { -abyss-text-markup: plain; }
```

Text fields never read tags.

## Effects

| Effect | Strength | Default strength |
| --- | --- | --- |
| `wave` | How far each letter rises and falls, in pixels | 4 |
| `shake` | How far each letter jumps, in pixels | 1.5 |
| `rainbow` | How colorful, from 0 to 1 | 0.9 |
| `fade` | How far letters fade out, from 0 to 1 | 0.65 |
| `bounce` | How high each letter hops, in pixels | 8 |
| `pop` | How much bigger each letter swells, as a part of its size | 0.35 |
| `spin` | How many times each letter turns around | 1 |

Speed is a multiple of the effect's own pace: 2 is twice as fast. Effects run on real time, so a paused game's menu still moves.

To move all of an element's text, set it in a sheet:

```css
.title  { -abyss-text-effect: wave; }
.damage { -abyss-text-effect: shake; -abyss-text-effect-strength: 3; }
.legend { -abyss-text-effect: rainbow; -abyss-text-effect-speed: 0.5; }
```

A tag inside the text wins over the element's effect for the letters it holds.

## The typewriter

`-abyss-text-reveal` reveals an element's text letter by letter, at that many letters a second. Each new text starts again.

```css
.dialogue { -abyss-text-reveal: 30; }
```

```csharp
// Show the "next" arrow once the line is out; skip ahead when the player presses a button.
if (line.WasTextRevealed) nextArrow.RemoveClass("hidden");
if (skip.WasClicked && !line.TextRevealed) line.RevealText();
```

| Member | Does |
| --- | --- |
| `WasTextRevealed` | Whether the last letter appeared since the frame before |
| `TextRevealed` | Whether all of the text is shown now. True when the element has no typewriter. |
| `RevealText()` | Shows the whole text at once |

The typewriter goes line by line, and along each line the way it reads: from the right for Hebrew, Arabic and other right-to-left text. Use `<pause=0.4>` for a beat before what follows.

## Outlines and glows

Give a whole element's letters an outline, a glow, or both, in its sheet: a width in pixels and a color, in either order.

```css
.score { -abyss-text-outline: 2px #101018; }
.title { -abyss-text-outline: 3px #301000; -abyss-text-glow: 12px #ffc040; }
```

The glow starts past the outline and fades out over its width. For part of a text, use tags: `<outline>` is 2 pixels of black and `<glow>` 8 pixels of white, unless they say otherwise.

```csharp
line.SetText("Press <outline=#000000 width=3>Space</outline> to <glow=#40c0ff>dive</glow>");
```

- Outlines and glows are drawn under the letters and over the text's shadow, and move, swell, turn and fade with their letters.
- They work with any font, and with a text material.
- A text whose `color` is `transparent` shows only its outline.
- A glow can grow over a transition, as on a hovered button: `transition: -abyss-text-glow-width 0.2s;`.
- Each letter's outline is worked out once for each size it's drawn at, not every frame.

## Text materials

A shader of your own can draw a text's letters, for gradients, shines, glows or a font that keeps its outline in its own pixels.

1. Make a **Text** shader: **+ ▸ Shader ▸ Text** in the Project panel. See [A text's shader](../graphics/shaders.md#a-texts-shader) for what it's given.
2. Make a material running it.
3. Give the material to the text in its **Material**, as you'd give any UI element one. From code, set the element's `Material`.

The material draws the text's letters instead of its box. Tags, effects and the typewriter still move, size, color and fade the letters, and the shader is given each letter as they leave it.

## Properties

| Property | Values | Default |
| --- | --- | --- |
| `-abyss-text-markup` | `tags`, `plain` | `tags` |
| `-abyss-text-effect` | `none`, `wave`, `shake`, `rainbow`, `fade`, `bounce`, `pop`, `spin` | `none` |
| `-abyss-text-effect-speed` | A number | 1 |
| `-abyss-text-effect-strength` | A number, 0 for the effect's own | 0 |
| `-abyss-text-reveal` | Letters a second, 0 for all at once | 0 |
| `-abyss-text-outline` | `none`, or a width and a color: `2px #101018` | `none` |
| `-abyss-text-outline-width`, `-abyss-text-outline-color` | The outline's width in pixels, and its color | 0, black |
| `-abyss-text-glow` | `none`, or a width and a color: `12px #ffc040` | `none` |
| `-abyss-text-glow-width`, `-abyss-text-glow-color` | How far the glow reaches past the outline, in pixels, and its color | 0, white |

Like other properties, they can be set over a rule in the Inspector, and the numbers can be animated by transitions.

## See also

- [Style sheets](style-sheets.md)
- [UI from code](binding.md)
- [Strings and translations](../localization/strings.md)
