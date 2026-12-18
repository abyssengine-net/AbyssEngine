# Game Center

The **Game Center** package keeps a game's [achievements](../achievements/achievements.md) in Game Center, in a game built for iOS. GameKit signs the player in as the game starts, and Game Center shows its own banner as an achievement completes. Your code is the same as in the editor, where Test Achievements keeps them.

## Set it up

1. Add **Game Center** in the Package Manager. It adds Achievements too, and a build for iOS is signed with the Game Center capability.
2. In App Store Connect, open the app with the same **Bundle Identifier** as **Player ▸ iOS**, and click **Game Center** in the sidebar.
3. Add each achievement with **Add Achievement**. Give it the achievement's **ID** from **Project Settings ▸ Achievements** as its achievement ID. If it has another, such as one shared by a group of games, list it in **Edit ▸ Project Settings ▸ Game Center**.
4. On the page of the app version you submit, select **Game Center**. Players get the achievements once App Review approves them.

Build for an iPhone and run it, signed in to Game Center. The log says `Game Center has the game's 5 achievements, and how far the player is in each` once they're loaded. Your Game Center friends see the achievements you earn while testing, even before release, so Apple suggests a separate Apple Account to test with.

| Property | Description |
| --- | --- |
| **Achievements** | The achievement ID App Store Connect has for an achievement, where it isn't the achievement's **ID** in **Project Settings ▸ Achievements**. |

## Achievements

List the achievements in **Project Settings ▸ Achievements**, and unlock them with the [Achievements](../achievements/achievements.md) package:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();

achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

Game Center knows an achievement by its **ID**, unless **Project Settings ▸ Game Center ▸ Achievements** gives it another.

- **Sign-in.** GameKit signs the player in as the game starts. If the player isn't signed in to Game Center, it shows its sign-in over the game. Until GameKit has signed the player in and loaded their achievements, what your game unlocks and counts waits, and is sent then. GameKit signs the player in again each time the game comes back to the front. If another player signed in meanwhile, their achievements are loaded.
- **Steps.** Game Center keeps how far the player is as a whole percent, not as steps. `SetProgress` reports the steps as a percent of the achievement's **Steps**, rounded down: 1 of 3 steps is 33%, and only the last step completes it.
- **Offline.** If Game Center can't be reached, what your game unlocks and counts is sent again each time the game comes back to the front, until the game quits.
- **What Game Center lacks.** Once the achievements are loaded, the log names each achievement of your list whose ID App Store Connect doesn't have.

## In the Scripting API

- [GameCenterSettings](../../api/abyss.gamecenter.gamecentersettings.md): Project Settings ▸ Game Center.

## See also

- [Achievements](../achievements/achievements.md)
- [Build for iOS](../getting-started/build.md#build-for-ios)
- [Using packages](../packages/using.md)
