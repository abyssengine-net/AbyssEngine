# Languages and strings

Localization shows your game in more than one language. You add languages to a project and keep the text in string tables. Images, sounds and fonts with a version for each language are [localized assets](assets.md).

## Turn it on

1. Open **Edit ▸ Project Settings ▸ Localization**.
2. Tick **Localize this game**.

The project gets `settings/localization.json`, with English as its first language.

| Property | Description |
| --- | --- |
| **Languages** | The game's languages, in menu order. **Add Language** adds one. |
| **Default** | The language the game is written in, marked with a star. |
| **Saved choice first** | Starts in the language the player chose last. |
| **Then the system's** | Otherwise starts in the system language, or one close to it. |
| **Missing strings** | **Fall back** to another language, or **Show their names** so gaps stand out. |
| **Notes for Translators** | Adds a **Note** column to the Localization window and spreadsheets. |

A language is a BCP 47 code, such as `en`, `zh-Hans` or `pt-BR`. A string missing from the player's language comes from its shorter code (`pt-BR` to `pt`), then from the default.

## String tables

A **string table** is a `.strings` file with an **entry** for each string, holding its text in every language. Create one with **Create ▸ String Table** in the Project panel. Each entry has a name, which code uses, and a fixed ID, so you can rename entries freely.

A string can have **arguments** in braces, such as `Score: {score}`. Your code gives their values. Write `{{` and `}}` for a brace. Numbers, dates and times are written the language's way, and can ask for a style, such as `{price:0.00}` (see [Numbers, dates and right-to-left](formats.md)).

### Plural forms

A string with a count, such as "5 coins", needs other words for other numbers. Languages use some of the Unicode CLDR plural forms **zero**, **one**, **two**, **few**, **many** and **other**. English uses **one** and **other**. Russian uses **one** for 1 and 21, **few** for 2 to 4, **many** for 5 to 20, and **other** for the rest. Japanese, Chinese and Korean use only **other**.

A plural entry has a text for each form in each language. The `count` argument picks the form. An empty form uses **other**.

## The Localization window

**Window ▸ Localization** edits your string tables. Double-clicking a table in the Project panel also opens it. The sheet has a row for each entry, or each plural form, and a column for each language. Missing text is tinted.

Type in a cell to edit it. An entry's menu has **Rename**, **Copy Code**, **Make Plural** or **Make Plain**, and **Delete**.

## Spreadsheets for translators

1. In the Localization window, click **Export**. **All Tables to a Folder** writes a file for each table.
2. Send the file to a translator, or open it in Google Sheets or Excel.
3. Click **Import** and pick the translated file.

Import shows what will change before it changes anything. It matches rows by **Id**, and doesn't add or delete entries. An empty cell changes nothing. Export's menu has two settings:

| Property | Description |
| --- | --- |
| **Separator** | **Comma** for Google Sheets and Excel in English, **Semicolon** for Excel in most of Europe, or **Tab** for a `.tsv`. |
| **Rows** | **All**, or **Missing a Translation** to send a translator only what's new. |

## Strings in code

The build writes code for each entry: `Strings`, then the table's file name, then the entry's name. An entry with arguments is a method that takes each of them. A wrong or deleted entry, or a wrong, missing or extra argument, is a build error.

```csharp
Title.Text = world.Localization.Text(Strings.Menu.Play);
Coins.Text = world.Localization.Text(Strings.Hud.Coins(coins));            // "Coins: {count}"
Price.Text = world.Localization.Text(Strings.Shop.Price(item, cost: 9.5)); // "{item} for {cost:0.00}"
```

The method's parameters are the arguments the default language's text names, in its order: `{count}` is `count`, and `{player name}` is `playerName`. A plural entry also takes the count its forms are picked by. Hover over an entry's name in the Localization window to see its code, or right-click it and choose **Copy Code**.

A translation that names an argument the default language's text doesn't have is a build warning, since your code can't fill it in. An entry with more than eight arguments stays a key. Fill it in with `Format` and each argument's name, as you would a string your game picks while it runs:

```csharp
Caption.Text = world.Localization.Format(sign.Caption, ("count", coins));
```

A system uses `context.Localization`, which several systems can use in parallel. You can call `Text`, `Format` and the `Format...` methods every frame: while the value stays the same, they return the same string and make no garbage. A new value, or a new language, gives a new string at once.

| Member of `world.Localization` | Description |
| --- | --- |
| `Enabled` | Whether the game is localized |
| `Languages` | The game's languages, each with its `Code`, `EnglishName` and `NativeName` |
| `Default` | The language the game is written in |
| `Language` | The player's language. Setting it switches every string and keeps the choice for the next start. |
| `Changed` | Raised when the language changes |
| `Text(Strings.Menu.Play)`, `Text(Strings.Hud.Coins(coins))` | A string in the player's language |
| `Format(key, arguments)` | A string your game picks while it runs, filled in with arguments by name |

For a language menu, bind a dropdown to the language (see [Dropdowns](../ui/binding.md#dropdowns)).

## Text in a UI document

To localize a text element:

1. Open the document and select the element.
2. Click **Localize**, the translate icon at the right of the **Text** row. It's there while the game is localized.
3. Pick a string table.
4. Type an entry name, or pick one from the list.
5. Click **Make Entry** to create an entry with the element's text, or **Use Entry** to use an existing one.

A **String** row under **Text** now names the entry. **Stop Localizing** in the same popup gives the element its own text back.

In code, `Localize` does the same for any element, with arguments. Setting `Text`, or calling `Unlocalize()`, stops it.

```csharp
Coins.Localize(Strings.Hud.Coins(coins));
```

Calling it every frame is fine, with no code to check whether the number changed. When the string and its arguments are the ones the element already shows, nothing happens. A new number is shown at once, and the engine fills the text in again when the language changes.

## Strings in components

A `LocalizedString` field, such as `public LocalizedString Caption;`, holds a string. In the Inspector it's a slot. Click it to pick an entry, or **Make Entry** to create one.

In code, read it with `context.Localization.Text(sign.Caption)`, or set it to a key such as `Strings.Menu.Play`. List items, data assets and project settings hold strings the same way.

## Playing in the editor and built games

Play starts in the language your settings pick. To try another, pick it from the language list in the Game panel's top row. Your pick isn't saved as the player's choice.

A built game can start in the language a store knows the player by: `world.Localization.StartIn("pt-BR")` shows it as the game starts, if the game has that language and the player hasn't picked one. It isn't saved as their choice. The [Steam](../steam/steam.md) package does this with the player's Steam language.

**Pseudo**, at the end of that list, tests your interface before any translation exists. Each string is accented, about a third longer, and bracketed, so `Settings` becomes `[Šéţţîñĝš···]`. Text that isn't localized stays plain, and text cut off by its box loses its closing bracket. Pseudo is in the editor only.

## Strings players download

A string table in an [add-on](../concepts/assets.md#add-ons) group is downloaded, and the build splits it by language, so players download only their own, such as `dialogs-ru.abypack`. [Localized assets](assets.md#in-a-build) go in the language packs too.

To download the strings of a language:

```csharp
Language russian = flow.Localization.Language;
IReadOnlyList<AddOn> needed = flow.Localization.AddOnsFor(russian);   // its strings not on the computer
long size = flow.Packs.SizeToDownload(needed);                         // for "Download 5 MB?"
foreach (AddOn addOn in needed)
{
    await flow.Packs.Download(addOn);
}
```

Until a language's strings are downloaded, they fall back as **Missing strings** says. Downloading a group's add-on also downloads its strings in the current language. To test a download prompt, set the Game panel's **Add-ons** to **To Download** and press Play.

## Notes

- Type Japanese, Chinese and Korean in the editor's text boxes with your system's input method, as in any other program. What it is composing shows at the caret, and the list it offers opens under the line. Number and password boxes turn it off. On a Mac, a Korean syllable still being composed when you press Enter is dropped.
- The editor can't draw Hindi and the other Indic scripts, Sinhala, Burmese or Khmer, so their cells show boxes. Write those strings in a spreadsheet and import it. They work in the game with a font that has them.

## In the Scripting API

- [Localization](../../api/abyss.core.localization.md): the game's languages and strings.
- [Language](../../api/abyss.core.language.md) and [PluralCategory](../../api/abyss.core.pluralcategory.md): a language, its names and its plural forms.
- [StringKey](../../api/abyss.core.stringkey.md) and [LocalizedText](../../api/abyss.core.localizedtext.md): a string's key, and a string with its arguments.
- [LocalizedValue](../../api/abyss.core.localizedvalue.md) and [LocalizedArgument](../../api/abyss.core.localizedargument.md): an argument's value, and an argument by name.
- [UiElement](../../api/abyss.core.uielement.md): `Localize` and `Unlocalize`.
- [LocalizedString](../../api/abyss.core.localizedstring.md): a string a component names.
- [LocalizationSettings](../../api/abyss.core.localizationsettings.md): the project's settings.

## See also

- [Numbers, dates and right-to-left](formats.md)
- [Localized images, sounds and fonts](assets.md)
- [Text](../ui/documents.md#text)
