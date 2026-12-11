# Bitmap Fonts

Bitmap fonts for AbyssEngine games: BMFont's `.fnt` files in its text format, with their pages, as
BMFont, Hiero and most font tools export them.

Put the `.fnt` and its pages in the game's assets. The editor imports it into a font, and a style
sheet names it as it names any font:

```css
@font-face { font-family: "Titans"; src: url("/fonts/Titans.fnt"); }
.title { font-family: "Titans"; font-size: 96px; }
```

Letters whose pixels are all white take the text's color; letters in colors, such as gamepad icons,
keep their own. Change that in the file's Inspector, under Tint.

The importer is also an example of a package's importer of files: see the engine's manual, Making a
package > Importers of files.

© Null Software LLC, 2026. MIT OR Apache-2.0.
