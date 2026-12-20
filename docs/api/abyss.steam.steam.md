# Steam

Class in `Abyss.Steam`, from `Abyss.Steam`.

Steam as the game plays: the player, the language they play it in, Steam's overlay, what the friends list shows them doing, and the game's stats and DLC of Project Settings \> Steam by their keys; and Steam's floating keyboard, which comes up by itself for a text field the player types into on a Steam Deck. The world's service: `world.Services.Get<Steam>()`. The game's achievements are `PlayerAchievements`', and its leaderboards `PlayerLeaderboards`', which Steam keeps in a build.

```csharp
public sealed class Steam
```

## Remarks

Where the game plays without Steam - Project Settings has no App ID, Steam isn't running, the game is a dedicated server - [`Steam.Connected`](abyss.steam.steam.md#connected) is false and every call does nothing, answering false or zero, so the same code runs with Steam and without it.

The package sends what changes to Steam itself: an unlocked achievement at the end of its frame, as Steam shows its popup only once it has it; stats at most once a minute, as Steam asks of a game (`ISteamUserStats::StoreStats`), or at once with [`Steam.Store`](abyss.steam.steam.md#store); and all of it as the game stops. A call that changes nothing sends nothing, so one made every frame costs nothing.

A key Project Settings no longer lists, or an API name Steam doesn't know, is said once in the log, and the call does nothing.

## Properties

### Connected

```csharp
public bool Connected { get; private set; }
```

Whether the game is connected to Steam, which all else here needs.

### Player

```csharp
public SteamPlayer Player { get; private set; }
```

The player on Steam; an ID of zero and no name where the game isn't connected.

### Language

```csharp
public string? Language { get; private set; }
```

The language the player plays the game in on Steam, as BCP 47 writes it: `en`, `zh-Hans`, `pt-BR`. A built game starts in it where the player hasn't chosen one in the game. Null where the game isn't connected.

### OverlayShown

```csharp
public bool OverlayShown { get; private set; }
```

Whether Steam's overlay is over the game: [`Steam.OverlayChanged`](abyss.steam.steam.md#overlaychanged) as a value. Steam draws it only over a game it started.

## Methods

### ShowProgress

```csharp
public void ShowProgress(AchievementKey achievement, int current, int max)
```

Shows the player Steam's popup of their progress toward `achievement`: `current` of `max`. It neither unlocks it nor keeps the progress, which `SetProgress` does; nothing where that progress was shown last, or it is unlocked.

**Parameters**

- `achievement`: The achievement: `Achievements.Collector`.
- `current`: How far the player is: 30 of 100 coins.
- `max`: How far it goes, more than `current`.

### Stat

```csharp
public double Stat(SteamStatKey stat)
```

The value of `stat`, a whole number for an Int stat; zero where the game isn't connected.

**Parameters**

- `stat`: The stat: `SteamStats.Kills`.

### SetStat

```csharp
public void SetStat(SteamStatKey stat, double value)
```

Sets `stat` to `value`, sent to Steam with the next send: a whole number for an Int stat. An Average Rate stat changes by [`AddToRate`](abyss.steam.steam.md#addtorate) alone.

**Parameters**

- `stat`: The stat: `SteamStats.Kills`.
- `value`: Its value.

### AddToStat

```csharp
public void AddToStat(SteamStatKey stat, double amount)
```

Adds `amount` to `stat`: a kill, a game won. Nothing for zero.

**Parameters**

- `stat`: The stat: `SteamStats.Kills`.
- `amount`: What to add, below zero to take away: a whole number for an Int stat.

### AddToRate

```csharp
public void AddToRate(SteamStatKey stat, double count, TimeSpan over)
```

Adds to an Average Rate stat, which Steam averages over the time the player plays: `count` over `over`, such as the meters run since the last time it was added to.

**Parameters**

- `stat`: The stat: `SteamStats.AverageSpeed`.
- `count`: What was counted, zero or more.
- `over`: The time it was counted over, more than zero.

### Has

```csharp
public bool Has(SteamDlcKey dlc)
```

Whether the player owns `dlc` and has it installed; false where the game isn't connected.

**Parameters**

- `dlc`: The DLC: `SteamDlc.Soundtrack`.

### ShowPresence

```csharp
public void ShowPresence(SteamPresenceKey presence, params ReadOnlySpan<SteamPresenceValue> values)
```

Shows the player's friends what they are doing, under their name in the friends list: `presence`'s token in the game's rich presence localization in Steamworks, in each friend's language, with `values` where its text names them, `%level%`. A value the last call gave and this one doesn't is taken away; nothing where all is as the last call left it, so one made every frame costs nothing.

**Parameters**

- `presence`: What the player is doing: `SteamPresence.AtLevel`.
- `values`: What its text shows: `("level", 3)`.

### ClearPresence

```csharp
public void ClearPresence()
```

Shows the player's friends nothing of what they are doing, only the game's name: in its menus. Nothing where nothing is shown.

### Store

```csharp
public void Store()
```

Sends what changed to Steam now, where anything did: at the end of a round or a level, where the game wants a stat's achievement to show at once. The package sends on its own too, so this is never needed.

## Events

### OverlayChanged

```csharp
public Action<bool>? OverlayChanged
```

Raised on the engine thread as Steam's overlay is shown, with true, and hidden, with false: where a game pauses.

### DlcInstalled

```csharp
public Action<SteamDlcKey>? DlcInstalled
```

Raised on the engine thread as the player gets a DLC of Project Settings \> Steam while the game plays.
