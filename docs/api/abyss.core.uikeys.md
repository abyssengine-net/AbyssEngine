# UiKeys

Enum in `Abyss.Core`, from `Abyss.Core`.

The keys an on-screen keyboard shows for a field, by what the field takes; numbered as the engine numbers them.

```csharp
public enum UiKeys : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Text` | 0 | Letters, for any text. |
| `Digits` | 1 | Digits alone: a Digits field, and a whole number none below zero. |
| `Decimal` | 2 | Digits and the decimal separator: a decimal none below zero. |
| `Signed` | 3 | Digits and punctuation, a minus among it: a number that takes one below zero. |
| `Phone` | 4 | A phone number's. |
| `Email` | 5 | An email address's. |
| `Url` | 6 | A web address's. |
| `Password` | 7 | A password's letters, which suggest nothing and learn nothing typed. |
| `Pin` | 8 | A PIN's digits alone, which learn nothing typed either. |
