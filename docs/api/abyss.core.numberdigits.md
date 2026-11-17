# NumberDigits

Enum in `Abyss.Core`, from `Abyss.Core`.

Which digits a game writes its numbers in.

```csharp
public enum NumberDigits
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Language` | 0 | Each language's as Unicode CLDR says it writes them: Bengali, Persian, Marathi, Burmese and Nepali their own, every other Latin ones. |
| `Latin` | 1 | Latin digits, 0 to 9, in every language. |
| `Native` | 2 | Each language's own where it has some: Arabic ١٢٣, Hindi १२३, Thai ๑๒๓. |
