# PlayerAchievements

Class in `Abyss.Achievements`, from `Abyss.Achievements`.

The player's achievements, Project Settings \> Achievements by their keys, kept by the service that runs where the game does: Test Achievements in the editor, and in a build the first a package added that runs there, such as Steam. The world's service: `world.Services.Get<PlayerAchievements>()`.

```csharp
public sealed class PlayerAchievements
```

## Remarks

The same calls go to every service, so the game's code is the same on each, with no `#if`. Where no service runs - a web build, a build for a store with none - [`PlayerAchievements.Service`](abyss.achievements.playerachievements.md#service) is null, and the calls change nothing kept.

A call that changes nothing sends nothing: an achievement unlocked once, or a count of steps the same as the last, so one made every frame costs nothing. What the game does before the service is picked, as its plugins build, is sent as soon as it is. Engine thread.

## Properties

### Service

```csharp
public string? Service { get; }
```

The name of the service that keeps the achievements, `Steam`; null before the game starts, or where none runs.

## Methods

### AddService

```csharp
public void AddService(IAchievementService service)
```

Gives a service to keep achievements where it [`IAchievementService.RunsHere`](abyss.achievements.iachievementservice.md#runshere): what a service's package does as its plugin builds. A built game uses the first given that runs where it does.

**Parameters**

- `service`: The service.

### Unlock

```csharp
public void Unlock(AchievementKey achievement)
```

Unlocks `achievement` for the player; nothing where it is unlocked already.

**Parameters**

- `achievement`: The achievement: `Achievements.FirstWin`.

### IsUnlocked

```csharp
public bool IsUnlocked(AchievementKey achievement)
```

Whether the player has `achievement`: unlocked in this game, or kept as theirs by the service.

**Parameters**

- `achievement`: The achievement: `Achievements.FirstWin`.

### SetProgress

```csharp
public void SetProgress(AchievementKey achievement, int steps)
```

Counts `steps` of an achievement that has [`AchievementDefinition.Steps`](abyss.achievements.achievementdefinition.md#steps), such as 30 of 100 coins found, where the service shows the player how far they are; the last of its steps unlocks it. Nothing where it is the count given last, or the achievement is unlocked.

**Parameters**

- `achievement`: The achievement: `Achievements.Collector`.
- `steps`: How many of its steps the player has taken; more than it has counts as all of them.

The game keeps its own count, as it does its other saves, and gives it here as it changes: a count is never added to, so one sent twice is counted once.
