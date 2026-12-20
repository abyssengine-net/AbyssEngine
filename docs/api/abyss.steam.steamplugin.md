# SteamPlugin

Class in `Abyss.Steam`, from `Abyss.Steam`.

Steam as a plugin: the [`Steam`](abyss.steam.steam.md) service, connected as the game starts - at Play in the editor, which Stop lets go of - and its events taken each frame, its floating keyboard shown for the field being typed into, and Steam given to `PlayerAchievements` and `PlayerLeaderboards` to keep the game's achievements and leaderboards. A built game opened outside Steam is opened again by Steam, and starts in the language the player plays it in there.

```csharp
public sealed class SteamPlugin : IPlugin
```

## Remarks

Built before the game's own plugins, so each finds the service as it builds, and Steam's language is the game's before its first scene reads a string.

## Constructors

### SteamPlugin

```csharp
public SteamPlugin()
```

Steam through Valve's library.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### Stopping

```csharp
public void Stopping(World world)
```

Sends what changed to Steam, and lets go of it.

**Parameters**

- `world`: The world, as the game left it.
