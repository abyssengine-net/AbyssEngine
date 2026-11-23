# Numbers, dates and right-to-left

Each language writes numbers, dates and times its own way, and some read right to left. The engine formats a string's arguments for the player's language, and mirrors your interface for Arabic, Hebrew, Persian and Urdu.

The formats are Unicode CLDR's, built in for 86 languages. Another language formats like its shorter code (`pt-BR` as `pt`), or else like English.

## Arguments by their kind

An argument is formatted by the type of value your code gives it:

| Type | Written as | In English · German |
| --- | --- | --- |
| `int`, `long`, `float`, `double`, `decimal` | A number | 1,234,567.5 · 1.234.567,5 |
| `DateTime`, `DateTimeOffset` | A date, in the player's time zone | Dec 31, 2026 · 31.12.2026 |
| `TimeSpan` | A length of time, in its two largest units | 2 hr, 5 min · 2 Std., 5 Min. |
| `string` | The text as it is, so `("year", "2026")` stays as written | |

```csharp
Label.Text = flow.Localization.Format(Strings.Hud.Gold, ("gold", gold), ("left", nextReward - DateTime.Now));
```

## Styles

A place can ask for a style after a colon, such as `{price:0.00}`. Each translation can use its own. A style that doesn't fit the argument leaves the place as written.

| Style | Description | In English |
| --- | --- | --- |
| `0.00`, `0.0#`, `0` | A number with at least the zeros' places, at most the zeros' and hashes' | 9.50 |
| `percent`, `percent 0.0` | A percent, where 0.45 is 45 | 45% |
| `compact` | A short number | 1.2M |
| `date`, `date short`, `date medium`, `date long`, `date full` | A date. `date` is medium. | Dec 31, 2026 |
| `time`, `time medium` | A time of day. `medium` has seconds. | 3:45 PM |
| `duration` | A length of time, the default | 2 hr, 5 min |
| `timer` | A length of time as a timer | 2:05:30 |
| `relative`, `relative-short` | A time from now, negative for the past, with long or short units | 5 minutes ago |

A relative time is formatted once, so "5 minutes ago" stays until the game formats the text again. There's no currency style, since store prices come already formatted.

## Formatting in code

`Localization` formats a value in the current language, for text that isn't in a string table:

```csharp
string fans = flow.Localization.FormatNumber(count, "compact");                 // 1.2M
string day = flow.Localization.FormatDate(DateTime.Now, DateLength.Long);       // December 31, 2026
string seen = flow.Localization.FormatRelative(TimeSpan.FromMinutes(-5));       // 5 minutes ago
```

`FormatTime` and `FormatDuration` work the same way.

## Digits

**Edit ▸ Project Settings ▸ Localization ▸ Digits** sets the digits:

| Digits | Description |
| --- | --- |
| **Each Language's** | Own digits for Bengali, Persian, Marathi, Burmese and Nepali, and Latin for the rest, Arabic included. |
| **Latin (123)** | Latin digits in every language. |
| **Each Language's Own** | Each language's own digits where it has them, such as Arabic ١٢٣ and Hindi १२३. |

## Right-to-left languages

Arabic, Hebrew, Persian and Urdu are shown right to left. `Localization.RightToLeft` says whether the game reads that way now.

Every UI document is mirrored. Elements lay out from the right, and text alignment, margins, padding and positions set in the Inspector swap. Borders, rounded corners and values your code sets stay as they are. The top element gets the class `rtl`, so `.rtl .clock { direction: ltr; }` keeps a part left to right.

`left`, `right` and `text-align: left` in a style sheet don't swap. For a side that follows the language, use logical properties, as on the web:

| Logical property | Description |
| --- | --- |
| `margin-inline-start`, `padding-inline-start`, `inset-inline-start`, `border-inline-start` | The left side in English, the right in Arabic |
| `margin-inline-end`, `padding-inline-end`, `inset-inline-end`, `border-inline-end` | The right side in English, the left in Arabic |
| `margin-inline`, `padding-inline`, `inset-inline`, `border-inline` | The start, then the end, as in `margin-inline: 4px 8px` |
| `border-start-start-radius`, `border-start-end-radius`, `border-end-start-radius`, `border-end-end-radius` | The corners, mirrored in Arabic |
| `text-align: start`, `text-align: end` | Left and right in English, right and left in Arabic |

The `border-inline` properties also take `-width` and `-color`.

Arabic, Hebrew and Persian need a font that has their letters. A [localized font](assets.md) can give each language its own, and a localized image can point an arrow the other way.

To mirror interface built in code outside a UI document, call `world.Ui.Mirror(root)` in C#, or add the `UiMirror` component in Rust.

## Try it in the editor

**Pseudo RTL**, after **Pseudo** in the Game panel's language list, shows the game right to left with mirrored default-language strings, so parts that don't mirror stand out. It's in the editor only.

## In the Scripting API

- [Localization](../../api/abyss.core.localization.md): `Format`, the `Format...` methods and `RightToLeft`.
- [LocalizedArgument](../../api/abyss.core.localizedargument.md): an argument.
- [DateLength](../../api/abyss.core.datelength.md), [DurationStyle](../../api/abyss.core.durationstyle.md), [RelativeStyle](../../api/abyss.core.relativestyle.md) and [NumberDigits](../../api/abyss.core.numberdigits.md).
- [GameUi](../../api/abyss.core.gameui.md): `Mirror`, for interface built in code.

## See also

- [Languages and strings](strings.md)
- [Localized images, sounds and fonts](assets.md)
- [Style sheets](../ui/style-sheets.md)
