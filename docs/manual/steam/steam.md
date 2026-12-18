# Steam

The **Steam** package connects a game sold on Steam to the Steam client, on Windows, Linux and macOS. The game is started through Steam, Steam keeps its [achievements](../achievements/achievements.md), and its code reaches the player's stats and DLC by keys, their Steam name and language, and the Steam overlay.

## Set it up

1. Add **Steam** in the Package Manager.
2. In **Edit ▸ Project Settings ▸ Steam**, enter your game's **App ID** from Steamworks. Until you have one, enter `480`, Valve's Spacewar, which every Steam account owns.
3. Start Steam and sign in, then press Play. The log says `connected to Steam as app 480`.

Steam connects only for an account that owns the game, and Steam's library has to show it. Steamworks gives your team keys for your own game.

| Property | Description |
| --- | --- |
| **App ID** | The game's App ID in Steamworks. With none, the game plays without Steam. |
| **Start Through Steam** | A build opened outside Steam closes, and Steam opens it again. On by default. |
| **Stats** | The game's stats, each with a **Name**, an **API Name** and its **Type** in Steamworks: **Int**, **Float** or **Average Rate**. |
| **DLC** | The game's DLC, each with a **Name** and its own **App ID**. |
| **Achievements** | What Steam knows an achievement by, where its **API Name** in Steamworks isn't the achievement's ID, and the **Progress Stat** that counts its steps. |

The lists give your code keys, as `SteamStats.Kills` and `SteamDlc.Soundtrack`. A key you remove from a list stops the build where code still uses it.

## Achievements

Steam keeps the game's achievements, which your code unlocks with the [Achievements](../achievements/achievements.md) package, installed with Steam. List them in **Project Settings ▸ Achievements**. Steam knows each by its **ID**, unless **Project Settings ▸ Steam ▸ Achievements** gives it another **API Name**, such as for a game already on Steam whose names differ:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();

achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

In a build Steam started, an unlock is sent to Steam at the end of the frame, and Steam shows its popup. Steam loads the player's achievements as the game connects, and an unlock before that waits for them, for up to 10 seconds. Once they're loaded, the log says which achievements of your list Steamworks doesn't have, such as one renamed there.

Steam counts an achievement's steps in a stat. In Steamworks, give the achievement a Progress Stat, an Int or Float stat, and pick that stat as its **Progress Stat** in **Project Settings ▸ Steam ▸ Achievements**. `SetProgress` then sets that stat, and Steam shows the player how far they are in their achievements. An achievement with no Progress Stat is unlocked by its last step, with no count kept on Steam.

`ShowProgress` shows Steam's popup of how far the player is, such as at 50 of 100 coins, without unlocking anything:

```csharp
steam.ShowProgress(Achievements.Collector, coins, 100);
```

## Stats

```csharp
Steam steam = world.Services.Get<Steam>();

steam.AddToStat(SteamStats.Kills, 1);
steam.SetStat(SteamStats.BestTime, 74.5);
steam.AddToRate(SteamStats.AverageSpeed, meters, TimeSpan.FromSeconds(seconds));
```

`Stat` reads what the player has. An Int stat takes whole numbers. An Average Rate stat, such as speed, changes only with `AddToRate`, which Steam averages over the time the player plays. A call that breaks the stat's Type is an error in the log.

Steam asks games to send stats no more than every few minutes. The package sends them at most once a minute, and as the game stops. Call `Store` to send them at once, such as at the end of a level, where a stat unlocks an achievement whose popup should show then.

Calls are cheap enough to make every frame. A stat set to the value it has sends nothing. Once Steam has loaded the player's stats, the log says which stats of your list Steamworks doesn't have.

## DLC

`Has(SteamDlc.Soundtrack)` says whether the player owns the DLC and has it installed. `DlcInstalled` is raised when the player gets one while the game plays.

```csharp
steam.DlcInstalled += dlc =>
{
    if (dlc == SteamDlc.Soundtrack)
    {
        UnlockMusicRoom();
    }
};
```

## The player and the overlay

`Player` is the player's Steam ID and name. `Language` is the language they play the game in on Steam, as a code such as `pt-BR`.

Steam's overlay opens over a game that Steam started, with Shift+Tab. `OverlayChanged` is raised as it opens and closes, which is where a game pauses. `OverlayShown` gives the same as a value. Steam doesn't draw it over Play in the editor.

## Without Steam

The game plays on without Steam when Steam isn't running, the project has no App ID, or the game is a dedicated server. `Connected` is then false, and every call does nothing and answers false or zero, so the same code runs with Steam and without it. The log says why the game isn't connected.

## Playing in the editor

Play connects as the project's App ID, and Stop disconnects. Achievements go to [Test Achievements](../achievements/achievements.md#test-achievements), so Play never unlocks one on your Steam account. Stats you change while testing are your account's, as Steamworks keeps them.

## Builds

The package goes into Windows, Linux and macOS builds, with Valve's library beside the game: `steam_api64.dll`, `libsteam_api.so` or `libsteam_api.dylib`. Android, iOS and web builds leave it out.

A game also sold outside Steam, such as on itch.io, has a [Build Profile](../getting-started/build.md#build-profiles) for each store. Pick only the Steam profiles under **Builds** in the Package Manager, give them a symbol such as `STEAM`, and keep the code that uses Steam inside `#if STEAM` (see [Which builds a package goes into](../packages/using.md#which-builds-a-package-goes-into)).

A build starts in the player's Steam language when the game has that language and the player hasn't picked one in the game. Play in the editor keeps the language the Game panel picks.

### Started through Steam

A build opened outside Steam, such as from its folder, closes, and Steam opens the copy installed from the player's library. That way Steam always knows the player and shows its overlay. A build that **Build And Run** starts plays as it is.

To open a build from its folder while you test, put a file named `steam_appid.txt` beside it, holding the App ID. Don't upload it to Steam. Turning off **Start Through Steam** does the same for every build.

### Saves in Steam Cloud

Steam Cloud keeps the player's saves across their computers. In Steamworks, turn on Auto-Cloud for the game and point it at the folder where the game keeps the player's files (see [player preferences](../scripting/preferences.md#where-a-players-data-is-kept)):

1. Add a root path with the root `WinAppDataLocal`, the subdirectory `Company/Product`, and the OS **[Cross-Platform]**.
2. Add root overrides for the other platforms: `MacAppSupport` for macOS and `LinuxXdgDataHome` for Linux, each with the same subdirectory.

`Company` and `Product` are the **Company Name** and **Product Name** in **Player** settings.

## In the Scripting API

- [Steam](../../api/abyss.steam.steam.md): stats, DLC, the player and the overlay.
- [SteamSettings](../../api/abyss.steam.steamsettings.md): Project Settings ▸ Steam.

## See also

- [Achievements](../achievements/achievements.md)
- [Using packages](../packages/using.md)
- [Languages and strings](../localization/strings.md)
- [Build your game](../getting-started/build.md)
