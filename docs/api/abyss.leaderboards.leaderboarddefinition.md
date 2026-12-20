# LeaderboardDefinition

Class in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

A leaderboard of the game, as Project Settings \> Leaderboards lists it.

```csharp
public sealed class LeaderboardDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `BestTime`, for `Leaderboards.BestTime`.

### Id

```csharp
public string Id { get; set; }
```

What the services know it by, such as its name in Steamworks, `Best Time`, unless a service's own page gives it another.

### Order

```csharp
public LeaderboardOrder Order { get; set; }
```

Which score is the best: the higher, for points, or the lower, for a time.

### Format

```csharp
public LeaderboardFormat Format { get; set; }
```

What its scores count, so a service shows them as such: a number, or a time in seconds or milliseconds.

## Methods

### IsBetter

```csharp
public bool IsBetter(long score, long other)
```

Whether `score` is better than `other`, by its [`LeaderboardDefinition.Order`](abyss.leaderboards.leaderboarddefinition.md#order).

**Parameters**

- `score`: The score that might be better.
- `other`: The score it is weighed against, such as the best kept so far.
