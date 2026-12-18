# SteamAchievement

Class in `Abyss.Steam`, from `Abyss.Steam`.

What Steam knows an achievement by, and the stat its steps are counted in, as Project Settings \> Steam lists it.

```csharp
public sealed class SteamAchievement
```

## Properties

### Achievement

```csharp
public AchievementKey Achievement { get; set; }
```

The achievement, one of Project Settings \> Achievements.

### ApiName

```csharp
public string ApiName { get; set; }
```

Its API Name in Steamworks, `ACH_WIN_ONE_GAME`; blank where that is the achievement's ID.

### ProgressStat

```csharp
public SteamStatKey? ProgressStat { get; set; }
```

The stat its steps are counted in, an Int or a Float stat, its Progress Stat in Steamworks; null where Steam keeps no count of them.
