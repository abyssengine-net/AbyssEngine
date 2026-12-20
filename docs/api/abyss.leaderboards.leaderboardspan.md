# LeaderboardSpan

Enum in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

Which scores [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loads, by when they were made: Google Play Games and Game Center keep today's and this week's apart from every score, each player's best of each.

```csharp
public enum LeaderboardSpan
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `AllTime` | 0 | Every score, whenever it was made: each player's best. |
| `ThisWeek` | 1 | This week's: Google Play Games' weekly scores, which it starts again each week, and Game Center's of the past week. |
| `Today` | 2 | Today's: Google Play Games' daily scores, which it starts again each day, and Game Center's of the past 24 hours. |
