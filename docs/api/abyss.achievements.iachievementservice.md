# IAchievementService

Interface in `Abyss.Achievements`, from `Abyss.Achievements`.

A service that keeps the player's achievements, such as Steam: what a service's package gives [`PlayerAchievements.AddService`](abyss.achievements.playerachievements.md#addservice) as its plugin builds.

```csharp
public interface IAchievementService
```

## Remarks

[`PlayerAchievements`](abyss.achievements.playerachievements.md) decides what is sent: each achievement unlocked once, each count of steps once, nothing of an achievement the service says the player has, and what the game did before the service was picked as soon as it is. A service only keeps what it is told, and sends it on its own when it can: one that has not yet loaded the player's achievements waits for them.

Its members are called on the engine thread, one at a time, and none may wait.

## Properties

### Name

```csharp
string Name { get; }
```

What it is called, in the log: `Steam`.

### RunsHere

```csharp
bool RunsHere { get; }
```

Whether it keeps achievements where the game runs, as the game starts: false where it has no way to, such as Steam not running.

## Methods

### IsUnlocked

```csharp
bool IsUnlocked(AchievementDefinition achievement)
```

Whether the player has `achievement`, as far as the service knows: false before it has loaded the player's.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.

### Unlock

```csharp
void Unlock(AchievementDefinition achievement)
```

Unlocks `achievement` for the player, showing the service's own popup where it has one.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.

### SetProgress

```csharp
void SetProgress(AchievementDefinition achievement, int steps)
```

Counts `steps` of `achievement`'s [`AchievementDefinition.Steps`](abyss.achievements.achievementdefinition.md#steps), up to all of them, after which it is told to [`IAchievementService.Unlock`](abyss.achievements.iachievementservice.md#unlock) it too. Keeps the count where the service counts steps, and does nothing where it does not.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.
- `steps`: How many of its steps the player has taken.
