# Achievements

The Achievements package unlocks a game's achievements, and counts the steps of those that take many, such as 100 coins found. Your code is the same whichever service keeps them: Steam in a Steam build, Google Play Games on Android, Game Center on iOS, and Test Achievements in the editor.

## The Achievements package

Achievements is the package `abyss.achievements`. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). A service's package, such as [Steam](../steam/steam.md), [Google Play Games](../google-play-games/google-play-games.md) or [Game Center](../game-center/game-center.md), installs it too.

## The list

In **Edit ▸ Project Settings ▸ Achievements**, list the game's achievements:

| Property | Description |
| --- | --- |
| **Name** | The key your code uses: `FirstWin` is `Achievements.FirstWin`. |
| **ID** | What the services know it by, such as its API Name in Steamworks, `ACH_WIN_ONE_GAME`. A service's own page in Project Settings can give it another ID there. |
| **Steps** | How many steps it takes, such as `100` coins found. `0` for one unlocked at once. |

A key you remove from the list stops the build where code still uses it.

## Unlocking

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();

achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);

if (achievements.IsUnlocked(Achievements.FirstWin))
{
    ShowGoldFrame();
}
```

`Unlock` unlocks an achievement, and the service shows its popup. `IsUnlocked` says whether the player has it: unlocked in this game, or kept as theirs by the service.

`SetProgress` gives how many steps of an achievement with **Steps** the player has taken, such as 30 of 100 coins, and the last step unlocks it. Your game keeps its own count, as it does its other saves, and gives the whole count each time, never what it adds.

Calls are cheap enough to make every frame. An achievement unlocked once, or a count the same as the last, sends nothing. What the game unlocks before it starts, such as in a plugin's `Build`, is sent once the service is picked.

`Service` names the service that keeps the achievements, such as `Steam`, and is null where none does.

## Which service keeps them

| Where the game runs | Service |
| --- | --- |
| Play in the editor | Test Achievements, even where Steam runs, so Play never changes your account's achievements. |
| A built game | The first service whose package is in the game and that runs there, such as Steam when Steam started the game. |
| A built game with no service there | None. The log says so, and what the game unlocks lasts while it plays. |

## Test Achievements

**Window ▸ Achievements ▸ Test Achievements** lists the achievements, with a check on each one unlocked and how many steps of each are counted. The log says `Achievements.FirstWin unlocked` as one is.

Test Achievements keeps them in the project's `cache/test-achievements.json`, so they last after Stop and after the editor closes, as a service's do. **Lock** locks one again, with its steps, to unlock it once more. **Reset All** locks them all.

## Making a service's package

A service's package lists `abyss.achievements` in its `dependencies` (see [Making a package](../packages/making.md)), and gives Achievements its service when its plugin builds. Its plugin builds after Achievements' and before the game's:

```csharp
[assembly: AbyssPlugin<ArcadePlugin>]

public sealed class ArcadePlugin : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.World.Services.Get<PlayerAchievements>().AddService(new ArcadeAchievements());
}
```

The service implements `IAchievementService`:

| Member | What it does |
| --- | --- |
| `Name` | What the service is called, in the log and in `Service`. |
| `RunsHere` | Whether it keeps achievements where the game runs, as the game starts. A built game uses the first that does. |
| `IsUnlocked` | Whether the player has the achievement there. |
| `Unlock` | Unlocks the achievement. |
| `SetProgress` | Counts its steps, where the service counts them. After the last step, `Unlock` is called too. |

Each member gets the achievement as an `AchievementDefinition`, with its `Id`. Where a service knows achievements by IDs of its own, give its settings a list of them by `AchievementKey`, as Steam's **Achievements** list does, and use the achievement's `Id` where the list gives none. Achievements calls the service on the engine thread, once for each change, and never for an achievement the service says the player has. A service that hasn't loaded the player's achievements yet keeps what it's told, and sends it once it has.

**Project Settings ▸ Achievements** holds nothing of one service. What only one needs, such as the stat Steam counts an achievement's steps in, goes on that service's settings page.

## In the Scripting API

- [PlayerAchievements](../../api/abyss.achievements.playerachievements.md): unlocking, counting steps and asking what the player has.
- [AchievementsSettings](../../api/abyss.achievements.achievementssettings.md): Project Settings ▸ Achievements.
- [IAchievementService](../../api/abyss.achievements.iachievementservice.md): what a service implements.

## See also

- [Steam](../steam/steam.md)
- [Google Play Games](../google-play-games/google-play-games.md)
- [Game Center](../game-center/game-center.md)
- [Using packages](../packages/using.md)
- [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)
