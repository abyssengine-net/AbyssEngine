# SteamStatKind

Enum in `Abyss.Steam`, from `Abyss.Steam`.

What a stat counts, as Steamworks types it.

```csharp
public enum SteamStatKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Int` | 0 | Whole numbers: kills, games won. Steamworks' INT. |
| `Float` | 1 | Decimals: distance, the best time. Steamworks' FLOAT. |
| `AverageRate` | 2 | An amount over time, which Steam averages: speed, kills an hour. Steamworks' AVGRATE. |
