# SteamSettings

Class in `Abyss.Steam`, from `Abyss.Steam`.

The game on Steam, Project Settings \> Steam: its App ID, whether a build is always started by Steam, the stats, DLC and rich presence it has there, each a key in the game's code, and what Steam knows each achievement by and counts its steps in. Kept in `settings/steam.json`, which a built game carries.

```csharp
public sealed class SteamSettings
```

## Remarks

The achievements themselves are Project Settings \> Achievements', which Steam keeps by each one's ID as its API Name in Steamworks, unless [`SteamSettings.Achievements`](abyss.steam.steamsettings.md#achievements) gives it another.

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

### ShowKeyboard

```csharp
public bool ShowKeyboard { get; set; }
```

Whether Steam's floating keyboard comes up for a text or number field the player types into while Steam runs in Big Picture, as on a Steam Deck in its Gaming Mode: off for a game that shows its own, by [`GameUi.Typing`](abyss.core.gameui.md#typing).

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

### RichPresence

```csharp
public List<SteamPresenceDefinition> RichPresence { get; set; }
```

What the friends list shows the player doing, each a key of `SteamPresence` in the game's code: a token of the game's rich presence localization in Steamworks, whose text each friend reads in their language.

### Achievements

```csharp
public List<SteamAchievement> Achievements { get; set; }
```

What Steam knows an achievement by, where its API Name in Steamworks isn't the achievement's ID, and the stat its steps are counted in, its Progress Stat in Steamworks, which `SetProgress` sets. One not listed is known by its ID, and unlocked by its last step with no count kept on Steam.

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

### TokenOf

```csharp
public string? TokenOf(SteamPresenceKey presence)
```

The token of the rich presence named `presence`, `#AtLevel`, or null where [`SteamSettings.RichPresence`](abyss.steam.steamsettings.md#richpresence) has none of that name.

**Parameters**

- `presence`

### ApiNameOf

```csharp
public string ApiNameOf(AchievementDefinition achievement)
```

What Steam knows `achievement` by, its API Name in Steamworks: the one [`SteamSettings.Achievements`](abyss.steam.steamsettings.md#achievements) gives it, or its ID.

**Parameters**

- `achievement`: The achievement, as Project Settings \> Achievements lists it.

### ProgressOf

```csharp
public SteamStatKey? ProgressOf(AchievementKey achievement)
```

The stat `achievement`'s steps are counted in, or null where none is.

**Parameters**

- `achievement`
