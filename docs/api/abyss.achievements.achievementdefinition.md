# AchievementDefinition

Class in `Abyss.Achievements`, from `Abyss.Achievements`.

An achievement of the game, as Project Settings \> Achievements lists it.

```csharp
public sealed class AchievementDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `FirstWin`, for `Achievements.FirstWin`.

### Id

```csharp
public string Id { get; set; }
```

What the services know it by, such as its API Name in Steamworks, `ACH_WIN_ONE_GAME`, unless a service's own page gives it another.

### Steps

```csharp
public int Steps { get; set; }
```

How many steps it takes, which [`PlayerAchievements.SetProgress`](abyss.achievements.playerachievements.md#setprogress) counts, and the last of which unlocks it: 100, for 100 coins found. Zero for one [`PlayerAchievements.Unlock`](abyss.achievements.playerachievements.md#unlock) unlocks at once.
