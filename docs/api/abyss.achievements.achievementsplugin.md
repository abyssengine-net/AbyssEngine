# AchievementsPlugin

Class in `Abyss.Achievements`, from `Abyss.Achievements`.

Achievements as a plugin: the [`PlayerAchievements`](abyss.achievements.playerachievements.md) service, made each time the game plays from Project Settings \> Achievements, and its service picked as the game starts - Test Achievements in the editor, else the first a service's package added that runs where the game does.

```csharp
public sealed class AchievementsPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a service's, and before the game's own, so each finds it as it builds: a service's package to add its service, the game to unlock what it unlocks as it starts. Its [`AchievementsPlugin.BeforeFirstScene`](abyss.achievements.achievementsplugin.md#beforefirstscene) runs before theirs too, so the service is picked by the time the game's own runs.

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
