# LeaderboardsPlugin

Class in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

Leaderboards as a plugin: the [`PlayerLeaderboards`](abyss.leaderboards.playerleaderboards.md) service, made each time the game plays from Project Settings \> Leaderboards, and its service picked as the game starts - Test Leaderboards in the editor, else the first a service's package added that runs where the game does.

```csharp
public sealed class LeaderboardsPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a service's, and before the game's own, so each finds it as it builds: a service's package to add its service, the game to submit what it submits as it starts. Its [`LeaderboardsPlugin.BeforeFirstScene`](abyss.leaderboards.leaderboardsplugin.md#beforefirstscene) runs before theirs too, so the service is picked by the time the game's own runs.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### BeforeFirstScene

```csharp
public Task BeforeFirstScene(GameStart start)
```

Picks the service, once every plugin has built and given the services it has.

**Parameters**

- `start`: The game starting.
