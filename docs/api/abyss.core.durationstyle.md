# DurationStyle

Enum in `Abyss.Core`, from `Abyss.Core`.

How a length of time is written: what [`FormatDuration`](abyss.core.localization.md#formatduration) and a string's `{left:duration}` and `{left:timer}` ask for.

```csharp
public enum DurationStyle
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Units` | 0 | Its two largest units of days, hours, minutes and seconds: `2 hr, 5 min`, `2 ч 5 мин`. |
| `Timer` | 1 | A timer: `2:05:30`, or `5:30` under an hour. |
