# MissingStrings

Enum in `Abyss.Core`, from `Abyss.Core`.

What a string none of the languages it is looked for in has shows, and where it is looked for.

```csharp
public enum MissingStrings
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `FallBack` | 0 | A string missing from the language in use is looked for in those it falls back to: its code shortened, then the default. |
| `ShowName` | 1 | A string missing from the language in use shows its name, `Menu.Play`, which shows a translation's gaps as the game plays. |
