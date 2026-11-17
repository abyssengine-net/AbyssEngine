# PluralCategory

Enum in `Abyss.Core`, from `Abyss.Core`.

The forms a string can have for a number, as Unicode CLDR names them; [`PluralCategory.Other`](abyss.core.pluralcategory.md) is every language's.

```csharp
public enum PluralCategory
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Zero` | 0 | Arabic's and Welsh's form for none, Latvian's for 0, 10 and 11 to 19. |
| `One` | 1 | The form for one, and in some languages for what ends in one: Russian 21. |
| `Two` | 2 | A form for two, as Arabic, Hebrew and Welsh have. |
| `Few` | 3 | A form for a few, as Russian's 2 to 4, Polish's and Czech's. |
| `Many` | 4 | A form for many, as Russian's 5 to 20 and Arabic's 11 to 99. |
| `Other` | 5 | Every language's form for what no other matched; Japanese's only one. |
