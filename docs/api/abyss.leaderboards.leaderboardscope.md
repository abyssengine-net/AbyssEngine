# LeaderboardScope

Enum in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

Whose scores [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loads.

```csharp
public enum LeaderboardScope
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Top` | 0 | The best scores of all, from the first rank down. |
| `AroundPlayer` | 1 | The scores around the player's own, the player in the middle; the top of the leaderboard where the player has no score. |
| `Friends` | 2 | The scores of the player's friends and the player, ranked among them. |
