# BitmapFontImporter

Class in `Abyss.BitmapFonts`, from `Abyss.BitmapFonts`.

Imports a bitmap font of BMFont's text format, `.fnt`, and its pages into a font, which a style sheet's `@font-face` names by the file: what BMFont, Hiero and most font tools export.

```csharp
public sealed class BitmapFontImporter : FileImporter<BitmapFontSettings>
```

## Remarks

Each `char` is a letter, its picture on its page, standing `base` pixels below the line's top; each `kerning` moves one letter nearer the one before it. A page is read as its picture is: its own size, whatever `scaleW` and `scaleH` say.

## Methods

### Import

```csharp
public override void Import(ImportContext context, in BitmapFontSettings settings)
```

**Parameters**

- `context`
- `settings`
