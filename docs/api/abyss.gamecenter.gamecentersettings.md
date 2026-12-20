# GameCenterSettings

Class in `Abyss.GameCenter`, from `Abyss.GameCenter`.

The game in Game Center, Project Settings \> Game Center: the ID App Store Connect has for each achievement and leaderboard, where it isn't its own, and why the game asks to see the player's friends. Kept in `settings/game-center.json`, which a built game carries.

```csharp
public sealed class GameCenterSettings
```

## Remarks

The achievements and leaderboards themselves are Project Settings \> Achievements' and Leaderboards', which Game Center keeps by each one's ID unless [`GameCenterSettings.Achievements`](abyss.gamecenter.gamecentersettings.md#achievements) or [`GameCenterSettings.Leaderboards`](abyss.gamecenter.gamecentersettings.md#leaderboards) gives it another: one App Store Connect has already, such as `net.example.game.first_win`, or one a group shares across games, `grp.first_win`.

## Properties

### Achievements

```csharp
public List<GameCenterAchievement> Achievements { get; set; }
```

The achievement ID App Store Connect has for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.

### Leaderboards

```csharp
public List<GameCenterLeaderboard> Leaderboards { get; set; }
```

The leaderboard ID App Store Connect has for a leaderboard, where it isn't the leaderboard's ID; one not listed is known by its ID.

### FriendsReason

```csharp
public string FriendsReason { get; set; }
```

Why the game asks to see the player's Game Center friends, which iOS shows as it asks, as friends' scores are loaded the first time: the app's `NSGKFriendListUsageDescription`.

## Methods

### IdOf

```csharp
public string IdOf(AchievementDefinition achievement)
```

What Game Center knows `achievement` by: the ID [`GameCenterSettings.Achievements`](abyss.gamecenter.gamecentersettings.md#achievements) gives it, or its own.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.

### IdOf

```csharp
public string IdOf(LeaderboardDefinition leaderboard)
```

What Game Center knows `leaderboard` by: the ID [`GameCenterSettings.Leaderboards`](abyss.gamecenter.gamecentersettings.md#leaderboards) gives it, or its own.

**Parameters**

- `leaderboard`: The leaderboard, as Project Settings \> Leaderboards lists it.
