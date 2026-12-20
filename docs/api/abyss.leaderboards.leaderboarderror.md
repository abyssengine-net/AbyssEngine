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
| `NotSignedIn` | 3 | The player isn't signed in to the service, which signs them in itself, as Google Play Games and Game Center do: loading again once they are can work. |
| `FriendsNotShared` | 4 | The player didn't let the game see their friends list, which the service asked them for as [`LeaderboardScope.Friends`](abyss.leaderboards.leaderboardscope.md) were loaded. |
| `Unsupported` | 5 | The service keeps no such scores, as Steam keeps no daily or weekly ones. |
| `Other` | 6 | Something else; the message says what. |
