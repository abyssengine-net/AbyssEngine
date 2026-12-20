# Game Center

The **Game Center** package keeps a game's [achievements](../achievements/achievements.md) and [leaderboards](../leaderboards/leaderboards.md) in Game Center, in a game built for iOS. GameKit signs the player in as the game starts, and Game Center shows its own banner as an achievement completes. Your code is the same as in the editor, where Test Achievements and Test Leaderboards keep them.

## Set it up

1. Add **Game Center** in the Package Manager. It adds Achievements and Leaderboards too, and a build for iOS is signed with the Game Center capability.
2. In App Store Connect, open the app with the same **Bundle Identifier** as **Player ▸ iOS**, and click **Game Center** in the sidebar.
3. Add each achievement with **Add Achievement**. Give it the achievement's **ID** from **Project Settings ▸ Achievements** as its achievement ID. If it has another, such as one shared by a group of games, list it in **Edit ▸ Project Settings ▸ Game Center**.
4. Add each leaderboard with **Add Leaderboard** in the same way, with the leaderboard's **ID** from **Project Settings ▸ Leaderboards** as its leaderboard ID.
5. On the page of the app version you submit, select **Game Center**. Players get the achievements and leaderboards once App Review approves them.

Build for an iPhone and run it, signed in to Game Center. The log says `Game Center has the game's 5 achievements, and how far the player is in each` once they're loaded. Your Game Center friends see the achievements you earn while testing, even before release, so Apple suggests a separate Apple Account to test with.

| Property | Description |
| --- | --- |
| **Achievements** | The achievement ID App Store Connect has for an achievement, where it isn't the achievement's **ID** in **Project Settings ▸ Achievements**. |
| **Leaderboards** | The leaderboard ID App Store Connect has for a leaderboard, where it isn't the leaderboard's **ID** in **Project Settings ▸ Leaderboards**. |
| **Friends Reason** | Why the game asks to see the player's friends, which iOS shows as it asks. A build for iOS puts it in the app's `Info.plist` as `NSGKFriendListUsageDescription`. |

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

## Leaderboards

List the leaderboards in **Project Settings ▸ Leaderboards**, and submit and load scores with the [Leaderboards](../leaderboards/leaderboards.md) package:

```csharp
PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>();

leaderboards.Submit(Leaderboards.HighScore, points);
LeaderboardResult today = await leaderboards.Load(Leaderboards.HighScore, LeaderboardScope.Top, 10, LeaderboardSpan.Today);
leaderboards.Show(Leaderboards.HighScore);
```

Game Center knows a leaderboard by its **ID**, unless **Project Settings ▸ Game Center ▸ Leaderboards** gives it another.

- **Sign-in.** A score submitted before GameKit has signed the player in waits, the best of each leaderboard, and is sent then. A `Load` made as GameKit signs the player in waits for it, and fails with `NotSignedIn` where the player didn't sign in.
- **Offline.** If Game Center can't be reached, the score is sent again each time the game comes back to the front, until the game quits.
- **Order.** Give each leaderboard the same score order in App Store Connect as its **Order** in **Project Settings ▸ Leaderboards**. Where loaded scores show they differ, the log says so.
- **Format.** App Store Connect's score format shows the scores. For a **Number**, choose **Integer**. For **Seconds**, choose **Elapsed Time**, to the second. Game Center's elapsed time counts hundredths of a second at most, so for **Milliseconds** choose **Fixed Point** with 3 decimal places, which shows 83456 as 83.456.
- **Spans.** A classic leaderboard keeps the scores of the past 24 hours, the past week and all time, so every `LeaderboardSpan` loads. A recurring leaderboard keeps those of its current occurrence: load `AllTime` there, as the others fail with `Unsupported`.
- **Friends.** The first time friends' scores are loaded, iOS asks the player to share their friends list, with your **Friends Reason**. `Load` fails with `FriendsNotShared` where they say no.
- **Its own screen.** `Show` opens Game Center's leaderboard screen over the game, of one leaderboard or of all of them.

## In the Scripting API

- [GameCenterSettings](../../api/abyss.gamecenter.gamecentersettings.md): Project Settings ▸ Game Center.

## See also

- [Achievements](../achievements/achievements.md)
- [Leaderboards](../leaderboards/leaderboards.md)
- [Build for iOS](../getting-started/build.md#build-for-ios)
- [Using packages](../packages/using.md)
