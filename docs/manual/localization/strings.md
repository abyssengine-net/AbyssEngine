# Languages and strings

Localization shows your game in more than one language. You turn it on for a project, add languages, and keep the text in string tables.

Images, sounds and fonts with a version for each language are [localized assets](assets.md).

## Turn it on

1. Open **Edit ▸ Project Settings ▸ Localization**.
2. Tick **Localize this game**.

The project gets `settings/localization.json`, with English as its first language. If you untick it later, the languages are kept.

| Property | Description |
| --- | --- |
| **Languages** | The game's languages, in menu order. Each has **Make Default** and **Remove** in its menu. |
| **Add Language** | Adds a language by name or code. |
| **Default** | The language the game is written in, marked with a star. Other languages fall back to it. |
| **Saved choice first** | Starts in the language the player chose last. |
| **Then the system's** | Otherwise starts in the system language, or one close to it, before the default. |
| **Missing strings** | **Fall back** shows the string from another language. **Show their names** shows the string's name, so gaps stand out. |
| **Notes for Translators** | Adds a **Note** column to the Localization window and exported spreadsheets. Notes don't go into builds. |

A language is a BCP 47 code: a language (`en`, `ru`), with a script (`zh-Hans`) or a region (`pt-BR`, `es-419`) when needed.

## String tables

Strings are kept in **string tables**, `.strings` files in your assets. Create one with **Create ▸ String Table** in the Project panel. A table has an **entry** for each string, with its text in every language. Each entry has a name, which code uses, and a fixed ID, so you can rename entries freely.

A table is JSON:

```json
{
  "abyssStrings": 1,
  "nextId": 5,
  "entries": {
    "Play": { "id": 1, "text": { "en": "Play", "ru": "Играть" } },
    "Coins": {
      "id": 4,
      "plural": "count",
      "text": {
        "en": { "one": "{count} coin", "other": "{count} coins" },
        "ru": { "one": "{count} монета", "few": "{count} монеты", "many": "{count} монет", "other": "{count} монеты" }
      }
    }
  }
}
```

### Arguments

A string can have **arguments** in braces: `Score: {score}`. Your code gives their values. An unknown name stays as written, so mistakes show. Write `{{` and `}}` for a brace.

Numbers, dates and times are written the language's way, and can ask for a style: `{price:0.00}`, `{day:date long}`, `{left:timer}`. See [Numbers, dates and right-to-left](formats.md).

### Plural forms

A string with a count, such as "5 coins", needs other words for other numbers. English has two forms. Russian has four: 1 монета, 2 монеты, 5 монет, 1,5 монеты. The engine uses Unicode CLDR plural rules:

| Form | Used for, in some languages |
| --- | --- |
| **zero** | Arabic's and Welsh's none; Latvian's 0, 10 and 11 to 19 |
| **one** | One; in Russian and Ukrainian also 21, 31, and so on |
| **two** | Two, in Arabic, Hebrew and Welsh |
| **few** | Russian's and Polish's 2 to 4, Czech's 2 to 4 |
| **many** | Russian's 5 to 20, Arabic's 11 to 99 |
| **other** | Everything else; Japanese, Chinese and Korean have only this |

A plural entry has a text for each form in each language. The `count` argument picks the form, unless the entry's `plural` names another argument. An empty form uses **other**. Numbers are read as written, so `1.0` coins is plural in English.

## The Localization window

**Window ▸ Localization** edits your string tables. Double-clicking a table in the Project panel also opens it.

The window lists **Tables** on the left, with how many strings each is missing, and **+** to add one. The sheet on the right has a row for each entry, or each plural form, and a column for each language. Missing text is tinted.

- Type in a cell to edit it. Each edit is one **Edit ▸ Undo** step.
- **+ Entry** adds an entry, and **Search** finds entries by name or text.
- An entry's menu has **Rename**, **Copy Code** (`Strings.Menu.Play`), **Make Plural** or **Make Plain**, and **Delete**.
- **Export** and **Import** write and read [spreadsheets for translators](#spreadsheets-for-translators).

## Spreadsheets for translators

**Export** in the Localization window writes the open table as a spreadsheet. **All Tables to a Folder** writes a file for each table, such as `General.csv`. Send it to a translator, or open it in Google Sheets or Excel, then **Import** the result.

A spreadsheet has the same layout as the window. Import matches rows by **Id**, so a key renamed after export still finds its entry.

| Id | Key | Form | en | ru |
| --- | --- | --- | --- | --- |
| 1 | Hello | | Hello | Привет |
| 3 | Points | one | {count} point | {count} очко |
| 3 | Points | few | | {count} очка |
| 3 | Points | other | {count} points | {count} очков |

Export's menu has two settings, kept on your computer:

| Property | Description |
| --- | --- |
| **Separator** | **Comma** for Google Sheets and Excel in English, **Semicolon** for Excel in most of Europe, or **Tab** for a `.tsv`. Files are UTF-8 with the byte-order mark Excel needs. |
| **Rows** | **All**, or **Missing a Translation** to send a translator only what's new. |

**Import** reads one or more spreadsheets into the tables they're named after, or else the open table. It shows what will change before it changes anything. An empty cell changes nothing, and Import doesn't add or delete entries. One **Edit ▸ Undo** takes back the whole import.

## Strings in code

The build writes a key for each entry: `Strings`, then the table's file name, then the entry's name. A wrong or deleted key is a build error. Hover a key to see its text in the default language.

```csharp
// Text, in the player's language.
Title.Text = world.Localization.Text(Strings.Menu.Play);

// With arguments, picking the plural form by the count.
Coins.Text = world.Localization.Format(Strings.Hud.Coins, ("count", coins));
Score.Text = world.Localization.Format(Strings.Hud.Score, ("score", score));
```

An argument is a name and a number or text, `("count", coins)`. A string that no language has shows its name, `Hud.Coins`.

A system uses `context.Localization`, which several systems can use in parallel:

```csharp
[AbyssSystem]
private static void ShowCoins(ref Wallet wallet, in SystemContext context)
{
    Log.Info(context.Localization.Format(Strings.Hud.Coins, ("count", wallet.Coins)));
}
```

| Member of `world.Localization` | Description |
| --- | --- |
| `Enabled` | Whether the game is localized |
| `Languages` | The game's languages, each with its `Code`, `EnglishName` and `NativeName` (Русский, Español) |
| `Default` | The language the game is written in |
| `Language` | The player's language. Set it to switch every string, and to keep the choice for the next start. |
| `Changed` | Raised when the language changes |
| `Text(key)`, `Format(key, arguments)` | A string in the player's language |

A language menu lists `Languages`, each by its own name:

```csharp
foreach (Language language in world.Localization.Languages)
{
    // A button showing language.NativeName, which sets:
    world.Localization.Language = language;
}
```

You can also use a [dropdown](../ui/documents.md#ui-dropdown) bound to the language. See [Dropdowns](../ui/binding.md#dropdowns).

### Which string a player sees

A string missing from the player's language comes from its shorter code (`pt-BR` to `pt`), then from the default. With **Show their names**, only the player's language is used.

## Text in a UI document

To localize a text element:

1. Open the document and select the element.
2. Click **Localize**, the translate icon at the right of the **Text** row. It's there while the game is localized.
3. Pick a string table.
4. Type an entry name, or pick one from the list. The name starts as the element's name.
5. Click **Make Entry** to create an entry with the element's text in the default language, or **Use Entry** to use an existing one.

The element now shows the entry in the current language. A **String** row under **Text** names the entry, such as `Menu ▸ Title`. Click it to pick another. **Stop Localizing** in the same popup gives the element its own text back. The document keeps that text, and shows it while the game isn't localized.

In code, `Localize` does the same for any element, with arguments:

```csharp
Coins.Localize(Strings.Hud.Coins, ("count", coins));
```

Call it again to change the arguments. Setting `Text`, or calling `Unlocalize()`, stops localizing.

## Strings in components

A `LocalizedString` field holds a string:

```csharp
[AbyssComponent]
public partial struct Sign
{
    public LocalizedString Caption;
}
```

In the Inspector the field is a slot that shows its string, such as `Menu ▸ Play`. Click it to pick an entry, or **Make Entry** to create one.

In code, read it in the player's language, or set it to a key:

```csharp
string caption = context.Localization.Text(sign.Caption);
string coins = context.Localization.Format(chest.Label, ("count", chest.Coins));
sign.Caption = Strings.Menu.Play;
```

The field stores the table and entry IDs, so renaming either breaks nothing. A scene also writes the entry's name:

```json
"Caption": { "string": "Menu.Play", "table": "0f8a3c2e7b1d4e5f9a6b8c7d6e5f4a3b", "entry": 1 }
```

List items, data assets and project settings hold strings the same way. An empty field gives empty text.

## Playing in the editor and built games

Play starts in the language your settings pick. While stopped, the editor shows the default language. Edits in the Localization window show right away during Play.

To try a language, pick it from the language list in the Game panel's top row. **Game's Choice** follows your settings. Your pick applies during Play and while stopped, and isn't saved as the player's choice. During Play, picking a language switches it right away.

### Pseudo-localization

**Pseudo**, at the end of the Game panel's language list, tests your interface before any translation exists. Each string is accented, about a third longer, and bracketed: `Settings` becomes `[Šéţţîñĝš···]`.

- Text that isn't localized stays plain.
- Text cut off by its box loses its closing bracket.
- Layouts get the longer text most languages need.

Pseudo is in the editor only, and is kept on your computer.

## Strings players download

A string table can go in an Addressables group like any asset. A table in an [add-on](../concepts/assets.md#add-ons) group is downloaded, and the build splits it by language, so players download only their own: `dialogs-en.abypack`, `dialogs-ru.abypack` and so on. Each is an add-on named like `Dialogs (ru)`. Other assets in the group go in `dialogs.abypack`, and [localized assets](assets.md#in-a-build) go in the language packs.

A game can ship a small table of the strings it needs first, and download a large one of dialogs:

```csharp
Language russian = flow.Localization.Language;
IReadOnlyList<AddOn> needed = flow.Localization.AddOnsFor(russian);   // its strings not on the computer
long size = flow.Packs.SizeToDownload(needed);                         // for "Download 5 MB?"
foreach (AddOn addOn in needed)
{
    await flow.Packs.Download(addOn);
}
```

- Players can pick a language before its strings are downloaded. Until then, its strings fall back as **Missing strings** says. Once the add-on is attached, they show and `Changed` is raised.
- Downloading a group's add-on also downloads its strings in the current language. **Remove** removes its strings in every language.
- String add-ons are hosted and updated like any add-on (see [Downloading add-ons](../concepts/assets.md#downloading-add-ons)).

To test a download prompt, set the Game panel's **Add-ons** to **To Download** and press Play.

## Notes

- The editor can't draw Hindi and the other Indic scripts, Sinhala, Burmese or Khmer, so their cells show boxes. Their strings work in the game with a font that has them. Write them in a spreadsheet and import it.
- A group of only string tables has no pack of its own. **Window ▸ Addressables** shows `add-on · dialogs-{language}.abypack` beside it.

## In the Scripting API

- [Localization](../../api/abyss.core.localization.md): the game's languages and strings, and the language the player uses.
- [Language](../../api/abyss.core.language.md) and [PluralCategory](../../api/abyss.core.pluralcategory.md): a language, its names and its plural forms.
- [StringKey](../../api/abyss.core.stringkey.md) and [LocalizedArgument](../../api/abyss.core.localizedargument.md): a string as code names it, and what fills it in.
- [UiElement](../../api/abyss.core.uielement.md): `Localize` and `Unlocalize`, an element's text made a string and its own again.
- [LocalizedString](../../api/abyss.core.localizedstring.md): a string a component names.
- [StringTable](../../api/abyss.core.stringtable.md) and [StringEntry](../../api/abyss.core.stringentry.md): a string table's file.
- [LocalizationSettings](../../api/abyss.core.localizationsettings.md) and [MissingStrings](../../api/abyss.core.missingstrings.md): the project's settings.

## See also

- [Numbers, dates and right-to-left](formats.md)
- [Localized images, sounds and fonts](assets.md)
- [Text](../ui/documents.md#text)
