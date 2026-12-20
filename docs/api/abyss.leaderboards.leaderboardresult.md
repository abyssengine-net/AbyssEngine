# LeaderboardResult

Record in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

What [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loaded: the scores, or why there are none.

```csharp
public record LeaderboardResult
```

## Constructors

### LeaderboardResult

```csharp
public LeaderboardResult(IReadOnlyList<LeaderboardEntry> Entries, LeaderboardEntry? Player = null, int? Total = null, LeaderboardFailure? Failure = null)
```

What [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loaded: the scores, or why there are none.

**Parameters**

- `Entries`: The scores, best first; none where loading failed.
- `Player`: The player's own score, ranked as `Entries` are, whether or not it is among them; null where the player has none.
- `Total`: How many scores there are in all: on the whole leaderboard, or among the friends; null where the service doesn't say.
- `Failure`: Why the scores couldn't be loaded; null where they were.

## Properties

### Entries

```csharp
public IReadOnlyList<LeaderboardEntry> Entries { get; init; }
```

The scores, best first; none where loading failed.

### Player

```csharp
public LeaderboardEntry? Player { get; init; }
```

The player's own score, ranked as `Entries` are, whether or not it is among them; null where the player has none.

### Total

```csharp
public int? Total { get; init; }
```

How many scores there are in all: on the whole leaderboard, or among the friends; null where the service doesn't say.

### Failure

```csharp
public LeaderboardFailure? Failure { get; init; }
```

Why the scores couldn't be loaded; null where they were.

## Methods

### Failed

```csharp
public static LeaderboardResult Failed(LeaderboardFailure failure)
```

A result with no scores, for `failure`.

**Parameters**

- `failure`: Why there are none.
