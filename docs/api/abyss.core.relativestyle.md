# RelativeStyle

Enum in `Abyss.Core`, from `Abyss.Core`.

How long a relative time is written: what [`FormatRelative`](abyss.core.localization.md#formatrelative) and a string's `{seen:relative}` and `{seen:relative-short}` ask for.

```csharp
public enum RelativeStyle
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Long` | 0 | Its unit's whole name: `5 minutes ago`, `in 3 hours`. |
| `Short` | 1 | Its unit's short name: `5 min. ago`, `in 3 hr.`. |
