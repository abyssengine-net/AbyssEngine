# Localized images, sounds and fonts

A **localized asset** is a `.localized` file that names a default file and a file for each language that needs its own. Use one for a picture with words on it, a voice-over, or a font with the letters a language needs. It works anywhere the image, sound or font does, and shows the file for the player's language.

Only images, sounds and fonts can be localized. In a game without languages, a localized asset shows its default.

## Make one

1. Right-click an image, sound or font in the Project panel.
2. Choose **Create Localized Asset**.

For `flag.png`, this creates `flag.localized` beside it, with `flag.png` as the default. If something already uses `flag.png`, the editor asks whether to change those uses:

- **Use flag.localized There** replaces every use with the localized asset, as one undo step.
- **Only Create It** changes nothing.

Code that loads `Addresses.Ui.Flag` doesn't change. Change it to `Addresses.Ui.FlagLocalized` yourself.

## Its files

Select the localized asset to see its files in the Inspector.

| Property | Description |
| --- | --- |
| **Default** | The file for every language without its own, the default language included. |
| **Languages** | A row for each language except the default. Drop a file on a row, or pick one. **None** falls back. |
| **Find by Name** | Fills empty rows from files named after the default and the language code: `flag-ru.png`, `flag.ru.png`, `flag_ru.png`, or `ru/flag.png`. |

Every file must be the same kind as the default. A language without a file falls back as a string does: `pt-BR` uses `pt`'s file if there is one, else the default.

## Using one

- **Images**: a Sprite's **Image**, a UI image, a material's texture slots, a style sheet's `url()`, and `world.LoadImage(Addresses.Ui.FlagLocalized)`.
- **Sounds**: an Audio Source's **Clip**, and `world.LoadAudioClip(Addresses.Voices.IntroLocalized)`.
- **Fonts**: a style sheet's `@font-face`. Make one localized font for each font the game uses:

```css
@font-face { font-family: "Body"; src: url("/fonts/Body.localized"); }
.text { font-family: "Body"; }
```

An addressable localized image or sound gets its own key, named like the file, such as `Addresses.Ui.FlagLocalized`. A localized font has no key, because only style sheets name fonts.

When the language changes, sprites, UI images, materials and text in localized fonts change with it. A sound that's playing finishes in its language.

## In a build

A localized asset is packed with every file it shows. In an [add-on](../concepts/assets.md#add-ons) group, it's split by language, like the group's [string tables](strings.md#strings-players-download). A Russian player downloads only the Russian voice-overs.

## In the editor

The Scene and Game panels show localized assets in the language picked in the Game panel's language list. **Pseudo** shows the defaults.

## Notes

- Fallback fonts, which fill in letters a font is missing, aren't supported yet.

## In the Scripting API

- [LocalizedAsset](../../api/abyss.core.localizedasset.md): a localized asset's file, its files and the file a language shows.
- [World.LocalizedFileOf](../../api/abyss.core.world.md): the file a localized asset shows now.

## See also

- [Languages and strings](strings.md)
- [Numbers, dates and right-to-left](formats.md)
- [Assets, identities and addresses](../concepts/assets.md)
