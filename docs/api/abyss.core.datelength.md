# DateLength

Enum in `Abyss.Core`, from `Abyss.Core`.

How long a date is written: what [`FormatDate`](abyss.core.localization.md#formatdate) and a string's `{day:date long}` ask for.

```csharp
public enum DateLength
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Short` | 0 | Numbers alone: `12/31/26`, `31.12.26`. |
| `Medium` | 1 | A short month: `Dec 31, 2026`, `31 дек. 2026 г.`; what `{day:date}` is. |
| `Long` | 2 | The month's name: `December 31, 2026`. |
| `Full` | 3 | The weekday and the month's name: `Thursday, December 31, 2026`. |
