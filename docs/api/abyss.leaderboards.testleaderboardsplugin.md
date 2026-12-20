# TestLeaderboardsPlugin

Class in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

The editor's Test Leaderboards, which keep the game's leaderboards as it plays there, and its window, Window \> Leaderboards \> Test Leaderboards: the player's best on each leaderboard, reset to try it once more.

```csharp
public sealed class TestLeaderboardsPlugin : IPlugin
```

## Remarks

Built as the editor opens the game, and kept while it plays, so what it keeps, in the project's cache, outlives each Play.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
