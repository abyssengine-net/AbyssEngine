# StylePropertyKind

Enum in `Abyss.Core`, from `Abyss.Core`.

How a property a stylesheet's rule sets is edited: what its value is.

```csharp
public enum StylePropertyKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Length` | 0 | A length: a number in a unit, or `auto`. |
| `Color` | 1 | A color. |
| `Keyword` | 2 | One of the words it names. |
| `Number` | 3 | A number. |
| `Text` | 4 | Anything else, edited as its text: a shadow, a gradient, a font, a grid's tracks. |
