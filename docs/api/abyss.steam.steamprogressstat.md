# SteamProgressStat

Class in `Abyss.Steam`, from `Abyss.Steam`.

The stat an achievement's steps are counted in on Steam, as Project Settings \> Steam lists it.

```csharp
public sealed class SteamProgressStat
```

## Properties

### Achievement

```csharp
public AchievementKey Achievement { get; set; }
```

The achievement, one of Project Settings \> Achievements with steps.

### Stat

```csharp
public SteamStatKey Stat { get; set; }
```

The stat its steps are counted in: an Int or a Float stat, the achievement's Progress Stat in Steamworks.
