# GooglePlayGamesSettings

Class in `Abyss.GooglePlayGames`, from `Abyss.GooglePlayGames`.

The game in Google Play Games Services, Project Settings \> Google Play Games: its project ID, and the ID Play Console made for each achievement and leaderboard. Kept in `settings/google-play-games.json`, which a built game carries.

```csharp
public sealed class GooglePlayGamesSettings
```

## Remarks

The achievements and leaderboards themselves are Project Settings \> Achievements' and Leaderboards', which Play Games keeps by each one's ID unless [`GooglePlayGamesSettings.Achievements`](abyss.googleplaygames.googleplaygamessettings.md#achievements) or [`GooglePlayGamesSettings.Leaderboards`](abyss.googleplaygames.googleplaygamessettings.md#leaderboards) gives it another: Play Console makes their IDs itself, such as `CgkI0vPx1tUWEAIQAQ`.

## Properties

### ProjectId

```csharp
public string ProjectId { get; set; }
```

The game's project ID in Play Console, under its name on the Play Games Services \> Configuration page: `1234567890`. A build for Android puts it in the app's manifest.

### Achievements

```csharp
public List<GooglePlayGamesAchievement> Achievements { get; set; }
```

The ID Play Console made for an achievement, where it isn't the achievement's ID; one not listed is known by its ID.

### Leaderboards

```csharp
public List<GooglePlayGamesLeaderboard> Leaderboards { get; set; }
```

The ID Play Console made for a leaderboard, where it isn't the leaderboard's ID; one not listed is known by its ID.

## Methods

### IdOf

```csharp
public string IdOf(AchievementDefinition achievement)
```

What Play Games knows `achievement` by: the ID [`GooglePlayGamesSettings.Achievements`](abyss.googleplaygames.googleplaygamessettings.md#achievements) gives it, or its own.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.

### IdOf

```csharp
public string IdOf(LeaderboardDefinition leaderboard)
```

What Play Games knows `leaderboard` by: the ID [`GooglePlayGamesSettings.Leaderboards`](abyss.googleplaygames.googleplaygamessettings.md#leaderboards) gives it, or its own.

**Parameters**

- `leaderboard`: The leaderboard, as Project Settings \> Leaderboards lists it.
