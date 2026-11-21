# Numbers, dates and right-to-left

Each language writes numbers, dates and times its own way, and some read right to left. The engine formats a string's arguments for the player's language, and mirrors your interface for Arabic, Hebrew, Persian and Urdu.

The formats are Unicode CLDR's, built in for 86 languages, so they match on every computer and in browsers. Another language formats like its shorter code (`pt-BR` as `pt`), or else like English.

## Arguments by their kind

An argument is formatted by the type of value your code gives it:

| Type | Written as | `{gold}` = 1234567.5, English · German · Russian |
| --- | --- | --- |
| `int`, `long`, `float`, `double`, `decimal` | A number | 1,234,567.5 · 1.234.567,5 · 1 234 567,5 |
| `DateTime`, `DateTimeOffset` | A date, in the player's time zone | Dec 31, 2026 · 31.12.2026 · 31 дек. 2026 г. |
| `TimeSpan` | A length of time, in its two largest units | 2 hr, 5 min · 2 Std., 5 Min. · 2 ч 5 мин |
| `string` | The text as it is | |

```csharp
Label.Text = flow.Localization.Format(Strings.Hud.Gold, ("gold", gold), ("left", nextReward - DateTime.Now));
```

A number given as text stays as written, such as a year: `("year", "2026")`. A number given as a number also picks the plural form.

A string is formatted in the language it came from. If a Russian game falls back to an English string, its numbers are English too.

## Styles

A place can ask for a style after a colon, `{price:0.00}`. Each translation can use its own.

| Style | For | `{x}` = | English | German |
| --- | --- | --- | --- | --- |
| `0.00`, `0.0#`, `0` | A number with at least the zeros' places, at most the zeros' and hashes', rounded half to even | 9.5 | 9.50 | 9,50 |
| `percent`, `percent 0.0` | A percent: 0.45 is 45 | 0.45 | 45% | 45 % |
| `compact` | A short number, two significant digits | 1234567 | 1.2M | 1,2 Mio. |
| `date`, `date short`, `date medium`, `date long`, `date full` | A date. `date` is medium. | Dec 31, 2026 | Dec 31, 2026 | 31.12.2026 |
| `time`, `time medium` | A time of day. `medium` has seconds. | 15:45:30 | 3:45 PM | 15:45 |
| `duration` | A length of time, the default | 7530 s | 2 hr, 5 min | 2 Std., 5 Min. |
| `timer` | A length of time as a timer | 7530 s | 2:05:30 | 2:05:30 |
| `relative` | A time from now, negative for the past | -300 s · -86400 s | 5 minutes ago · yesterday | vor 5 Minuten · gestern |
| `relative-short` | The same with short units | -300 s | 5 min. ago | vor 5 Min. |

A style that doesn't fit the argument, or a misspelled one, leaves the place as written.

A relative time is formatted once, so "5 minutes ago" stays until the game formats the text again. Give it a `TimeSpan`, such as `seenAt - DateTime.Now`.

There's no currency style. Store prices come already formatted.

## Formatting in code

`Localization` formats a value in the current language, for text that isn't in a string table:

```csharp
Localization localization = flow.Localization;
string gold = localization.FormatNumber(1234567.5);                         // 1,234,567.5
string fans = localization.FormatNumber(fans, "compact");                    // 1.2M
string day = localization.FormatDate(DateTime.Now, DateLength.Long);         // December 31, 2026
string time = localization.FormatTime(DateTime.Now);                         // 3:45 PM
string left = localization.FormatDuration(TimeSpan.FromSeconds(330), DurationStyle.Timer); // 5:30
string seen = localization.FormatRelative(TimeSpan.FromMinutes(-5));          // 5 minutes ago
string next = localization.FormatRelative(reset, RelativeStyle.Short);         // in 3 hr., from a DateTime
```

`FormatNumber` throws for a style that isn't a number style.

## Digits

**Edit ▸ Project Settings ▸ Localization ▸ Digits** sets the digits:

| Digits | Description |
| --- | --- |
| **Each Language's** | CLDR's choice: their own digits for Bengali, Persian, Marathi, Burmese and Nepali, Latin for the rest, Arabic included. |
| **Latin (123)** | Latin digits in every language. |
| **Each Language's Own** | Each language's own digits where it has them: Arabic ١٢٣, Hindi १२३, Thai ๑๒๓. |

## Right-to-left languages

Arabic, Hebrew, Persian and Urdu are shown right to left. `Language.RightToLeft` says whether a language reads that way, and `Localization.RightToLeft` whether the game does now.

Every UI document is mirrored. Elements lay out from the right, so a row starts at the right and a bar fills from the right. Left and right text alignment swap. Margins, padding and positions set in the Inspector swap too. Borders and rounded corners don't, so a shape drawn with borders, like a dropdown's arrow, keeps its shape. Values your code sets stay as they are.

The top element gets the class `rtl`, so a sheet can keep a part left to right:

```css
.rtl .clock { direction: ltr; }
```

In a style sheet, `left`, `right` and `text-align: left` don't swap. For a side that follows the language, use logical properties, as on the web:

| Logical property | In English | In Arabic |
| --- | --- | --- |
| `margin-inline-start`, `margin-inline-end`, `margin-inline` | `margin-left`, `margin-right` | `margin-right`, `margin-left` |
| `padding-inline-start`, `padding-inline-end`, `padding-inline` | `padding-left`, `padding-right` | the other way |
| `inset-inline-start`, `inset-inline-end`, `inset-inline` | `left`, `right` | the other way |
| `border-inline-start`, `border-inline-end`, `border-inline`, with `-width` and `-color` | `border-left`, `border-right` | the other way |
| `border-start-start-radius`, `border-start-end-radius`, `border-end-start-radius`, `border-end-end-radius` | top-left, top-right, bottom-left, bottom-right | top-right, top-left, bottom-right, bottom-left |
| `text-align: start`, `text-align: end` | left, right | right, left |

```css
.badge { inset-inline-end: 8px; }        /* right in English, left in Arabic */
.icon { margin-inline-end: 10px; }
```

`margin-inline: 4px 8px` sets the start to 4px and the end to 8px.

Text is joined and read from the right wherever it's drawn. Arabic, Hebrew and Persian need a font that has their letters, which a [localized font](assets.md) can give each language. An image that points one way, such as an arrow, can be a [localized image](assets.md) with an Arabic file.

To mirror interface built in code outside a UI document, call `world.Ui.Mirror(root)` in C#, or add the `UiMirror` component in Rust. It mirrors the node and its children, and restores them when the language reads left to right again.

## Try it in the editor

**Pseudo RTL**, after **Pseudo** in the Game panel's language list, shows the game right to left with mirrored default-language strings. Parts that don't mirror stand out before you have a translation or an Arabic font. It's in the editor only.

## Notes

- The engine reads a mirrored document's sheets as right-to-left copies, `menu.rtl.css` for `menu.css`. A file of your own named `.rtl.css` isn't read as itself.

## In the Scripting API

- [Localization](../../api/abyss.core.localization.md): `Format`, `FormatNumber`, `FormatDate`, `FormatTime`, `FormatDuration`, `FormatRelative`, `RightToLeft`.
- [LocalizedArgument](../../api/abyss.core.localizedargument.md) and [ArgumentKind](../../api/abyss.core.argumentkind.md): an argument and the kind of value it holds.
- [DateLength](../../api/abyss.core.datelength.md), [DurationStyle](../../api/abyss.core.durationstyle.md), [RelativeStyle](../../api/abyss.core.relativestyle.md) and [NumberDigits](../../api/abyss.core.numberdigits.md).
- [GameUi](../../api/abyss.core.gameui.md): `Mirror`, for interface built in code.

## See also

- [Languages and strings](strings.md)
- [Localized images, sounds and fonts](assets.md)
- [Style sheets](../ui/style-sheets.md)
