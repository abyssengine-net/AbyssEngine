# AchievementsSettings

Class in `Abyss.Achievements`, from `Abyss.Achievements`.

The game's achievements, Project Settings \> Achievements: each named for code, known to the services that keep them by one ID, and counted in steps where it has any. Kept in `settings/achievements.json`, which a built game carries.

```csharp
public sealed class AchievementsSettings
```

## Remarks

Nothing here belongs to one service. A service's own package keeps what only it needs on a page of its own, such as the stat Steam counts an achievement's steps in; each service knows an achievement by its [`AchievementDefinition.Id`](abyss.achievements.achievementdefinition.md#id), which is set up the same in each service's console.

## Properties

### Achievements

```csharp
public List<AchievementDefinition> Achievements { get; set; }
```

The achievements, each a key of `Achievements` in the game's code.

## Methods

### Of

```csharp
public AchievementDefinition? Of(AchievementKey achievement)
```

The achievement named `achievement`, or null where none is.

**Parameters**

- `achievement`
