# GameCenterSettings

Class in `Abyss.GameCenter`, from `Abyss.GameCenter`.

The game in Game Center, Project Settings \> Game Center: the achievement ID App Store Connect has for each achievement, where it isn't the achievement's own. Kept in `settings/game-center.json`, which a built game carries.

```csharp
public sealed class GameCenterSettings
```

## Remarks

The achievements themselves are Project Settings \> Achievements', which Game Center keeps by each one's ID unless [`GameCenterSettings.Achievements`](abyss.gamecenter.gamecentersettings.md#achievements) gives it another: one App Store Connect has already, such as `net.example.game.first_win`, or one an achievement group shares across games, `grp.first_win`.

## Properties

### Achievements

```csharp
public List<GameCenterAchievement> Achievements { get; set; }
```

The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.

## Methods

### IdOf

```csharp
public string IdOf(AchievementDefinition achievement)
```

What Game Center knows `achievement` by: the ID [`GameCenterSettings.Achievements`](abyss.gamecenter.gamecentersettings.md#achievements) gives it, or its own.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.
