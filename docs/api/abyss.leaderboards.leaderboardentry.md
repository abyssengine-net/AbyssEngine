# LeaderboardEntry

Record in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

A player's score on a leaderboard, as [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loaded it.

```csharp
public record LeaderboardEntry
```

## Constructors

### LeaderboardEntry

```csharp
public LeaderboardEntry(int Rank, string Name, long Score, bool IsPlayer)
```

A player's score on a leaderboard, as [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loaded it.

**Parameters**

- `Rank`: Its place, from 1 for the best: on the whole leaderboard, or among the friends where [`LeaderboardScope.Friends`](abyss.leaderboards.leaderboardscope.md) were loaded.
- `Name`: The name the player who made it has on the service, as others see it.
- `Score`: The score.
- `IsPlayer`: Whether it is the score of the player playing the game.

## Properties

### Rank

```csharp
public int Rank { get; init; }
```

Its place, from 1 for the best: on the whole leaderboard, or among the friends where [`LeaderboardScope.Friends`](abyss.leaderboards.leaderboardscope.md) were loaded.

### Name

```csharp
public string Name { get; init; }
```

The name the player who made it has on the service, as others see it.

### Score

```csharp
public long Score { get; init; }
```

The score.

### IsPlayer

```csharp
public bool IsPlayer { get; init; }
```

Whether it is the score of the player playing the game.
