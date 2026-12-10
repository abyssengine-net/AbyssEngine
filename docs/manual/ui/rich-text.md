# Rich text and text effects

A UI text can be formatted and animated by tags written in it, and a whole element's letters can move with a style property. Letters can wave, shake, run through colors, fade in and out or hop, and a typewriter can reveal a line letter by letter.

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
| `<wave>`, `<shake>`, `<rainbow>`, `<fade>`, `<bounce>` | Move or color the letters inside (see [Effects](#effects)) |
| `<pause=0.4>` | The typewriter waits 0.4 seconds here. It has no closing tag. |

- `<i>` uses the font's italic style. The engine's default font has none, so give the text a font with an italic to slant it.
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

Speed is a multiple of the effect's own pace: 2 is twice as fast. Effects run on real time, so a paused game's menu still moves.

To move all of an element's text, set it in a sheet:

```css
.title  { -abyss-text-effect: wave; }
.damage { -abyss-text-effect: shake; -abyss-text-effect-strength: 3; }
.legend { -abyss-text-effect: rainbow; -abyss-text-effect-speed: 0.5; }
```

A tag inside the text wins over the element's effect for the letters it holds.

Effects move, color and fade letters. They don't change a letter's size or turn it.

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

## Properties

| Property | Values | Default |
| --- | --- | --- |
| `-abyss-text-markup` | `tags`, `plain` | `tags` |
| `-abyss-text-effect` | `none`, `wave`, `shake`, `rainbow`, `fade`, `bounce` | `none` |
| `-abyss-text-effect-speed` | A number | 1 |
| `-abyss-text-effect-strength` | A number, 0 for the effect's own | 0 |
| `-abyss-text-reveal` | Letters a second, 0 for all at once | 0 |

Like other properties, they can be set over a rule in the Inspector, and the numbers can be animated by transitions.

## See also

- [Style sheets](style-sheets.md)
- [UI from code](binding.md)
- [Strings and translations](../localization/strings.md)
