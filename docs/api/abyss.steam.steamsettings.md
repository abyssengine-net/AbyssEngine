# SteamSettings

Class in `Abyss.Steam`, from `Abyss.Steam`.

The game on Steam, Project Settings \> Steam: its App ID, whether a build is always started by Steam, the stats and DLC it has there, each a key in the game's code, and the stat each achievement's steps are counted in. Kept in `settings/steam.json`, which a built game carries.

```csharp
public sealed class SteamSettings
```

## Remarks

The achievements themselves are Project Settings \> Achievements', which Steam keeps by each one's ID as its API Name in Steamworks.

## Properties

### AppId

```csharp
public uint AppId { get; set; }
```

The game's App ID in Steamworks; Valve's Spacewar, 480, tries Steam out before the game has its own. Zero plays without Steam.

### StartThroughSteam

```csharp
public bool StartThroughSteam { get; set; }
```

Whether a build opened outside Steam closes and is opened again by Steam, so Steam always knows the player and shows its overlay. A build the editor starts, or one beside a `steam_appid.txt`, plays as it is.

### Stats

```csharp
public List<SteamStatDefinition> Stats { get; set; }
```

The game's stats, each a key of `SteamStats` in the game's code.

### Dlc

```csharp
public List<SteamDlcDefinition> Dlc { get; set; }
```

The game's DLC, each a key of `SteamDlc` in the game's code.

### Progress

```csharp
public List<SteamProgressStat> Progress { get; set; }
```

The stat each achievement with steps is counted in, as Steamworks has it as the achievement's Progress Stat: what `SetProgress` sets on Steam. One not listed is unlocked by its last step, with no count kept on Steam.

## Methods

### Of

```csharp
public SteamStatDefinition? Of(SteamStatKey stat)
```

The stat named `stat`, or null where none is.

**Parameters**

- `stat`

### Of

```csharp
public SteamDlcDefinition? Of(SteamDlcKey dlc)
```

The DLC named `dlc`, or null where none is.

**Parameters**

- `dlc`

### ProgressOf

```csharp
public SteamStatKey? ProgressOf(AchievementKey achievement)
```

The stat `achievement`'s steps are counted in, or null where none is.

**Parameters**

- `achievement`
