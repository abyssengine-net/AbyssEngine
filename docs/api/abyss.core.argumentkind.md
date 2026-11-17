# ArgumentKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What kind of value a string's argument holds, which says how it is written.

```csharp
public enum ArgumentKind : byte
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Text` | 0 | Text, written as it is: a name, a year, a player's ID. |
| `Number` | 1 | A number, written as the language writes numbers: grouped, its point the language's, its digits the game's. |
| `Date` | 2 | A date and time of day, the player's own, written in the language's date or time pattern. |
| `Duration` | 3 | A length of time, written in the language's units or as a timer. |
