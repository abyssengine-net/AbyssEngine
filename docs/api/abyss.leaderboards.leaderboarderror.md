# LeaderboardError

Enum in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

What kind of thing kept a leaderboard's scores from being loaded.

```csharp
public enum LeaderboardError
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NoService` | 0 | No leaderboard service runs where the game does: no service's package in the game is for this platform. |
| `UnknownLeaderboard` | 1 | The leaderboard isn't in Project Settings \> Leaderboards with an ID, or the service doesn't have it. |
| `NotConnected` | 2 | The service can't be reached now: no network, or its app isn't running. Trying again later can work. |
| `Other` | 3 | Something else; the message says what. |
