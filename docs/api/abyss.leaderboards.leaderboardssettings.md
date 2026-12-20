# LeaderboardsSettings

Class in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

The game's leaderboards, Project Settings \> Leaderboards: each named for code, known to the services that keep it by its ID unless a service gives it another, with which score is the best and what its scores count. Kept in `settings/leaderboards.json`, which a built game carries.

```csharp
public sealed class LeaderboardsSettings
```

## Remarks

Nothing here belongs to one service. A service's own package keeps what only it needs on a page of its own, such as the ID it knows a leaderboard by where that isn't its [`LeaderboardDefinition.Id`](abyss.leaderboards.leaderboarddefinition.md#id), as where the service makes its IDs itself.

## Properties

### Leaderboards

```csharp
public List<LeaderboardDefinition> Leaderboards { get; set; }
```

The leaderboards, each a key of `Leaderboards` in the game's code.

## Methods

### Of

```csharp
public LeaderboardDefinition? Of(LeaderboardKey board)
```

The leaderboard named `board`, or null where none is.

**Parameters**

- `board`
