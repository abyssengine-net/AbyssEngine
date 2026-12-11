# LetterTint

Enum in `Abyss.BitmapFonts`, from `Abyss.BitmapFonts`.

Which letters of a bitmap font the text's color tints.

```csharp
public enum LetterTint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `WhiteLetters` | 0 | Those whose pixels are all white, their shape in their alpha, as a font's letters are; one in colors, an icon, keeps its own. |
| `All` | 1 | All of them: each picture times the text's color. |
| `None` | 2 | None: each drawn in its own colors, whatever the text's. |
