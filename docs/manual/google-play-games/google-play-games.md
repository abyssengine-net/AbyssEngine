# Google Play Games

The **Google Play Games** package keeps a game's [achievements](../achievements/achievements.md) and [leaderboards](../leaderboards/leaderboards.md) in Google Play Games Services, in a game built for Android. Play Games signs the player in as the game starts, and shows its own popup as an achievement unlocks. Your code is the same as in the editor, where Test Achievements and Test Leaderboards keep them.

## Set it up

1. Add **Google Play Games** in the Package Manager. It adds Achievements and Leaderboards too.
2. In Play Console, set up Play Games Services for the app with the same **Package Name** as **Player ▸ Android**.
3. Add an Android credential with that package name and the SHA-1 fingerprint of the key the app is signed with. For an app Google Play delivers, that's the app signing key on Play Console's **App integrity** page. For one you install yourself, it's your own release key. Play Games signs no one in to an app whose key it doesn't know.
4. Create the achievements and leaderboards in Play Console. Play Console makes each one's ID, such as `CgkI0vPx1tUWEAIQAQ`.
5. In **Edit ▸ Project Settings ▸ Google Play Games**, enter the **Project ID** shown under the game's name on Play Console's **Configuration** page, and list each achievement's and leaderboard's ID.
6. Add your Google account as a tester. Until you publish Play Games Services, only testers can sign in.

Build for Android and play. The log says `Google Play Games has the player's 5 achievements of the game` once they're loaded.

| Property | Description |
| --- | --- |
| **Project ID** | The game's project ID in Play Console, such as `1234567890`. A build for Android needs it. |
| **Achievements** | The **ID** Play Console made for an achievement, where it isn't the achievement's **ID** in **Project Settings ▸ Achievements**. |
| **Leaderboards** | The **ID** Play Console made for a leaderboard, where it isn't the leaderboard's **ID** in **Project Settings ▸ Leaderboards**. |

## Signing in

Play Games signs the player in as the game starts. A player who declined is asked again only when the game asks, such as from a button:

```csharp
GooglePlayGames games = world.Services.Get<GooglePlayGames>();

if (games.RunsHere && !games.SignedIn)
{
    ShowSignInButton(async () => await games.SignIn());
}
```

`SignIn` shows Play Games' sign-in over the game and answers whether the player is signed in once it closes. What waited for the player is sent once they are. Where they were signed in already, it answers true at once. `SignedIn` is cheap enough to read every frame, so a button can hide itself once the player has signed in. `RunsHere` is false in the editor and off Android, where `SignIn` answers false and asks nothing.

## Achievements

List the achievements in **Project Settings ▸ Achievements**, and unlock them with the [Achievements](../achievements/achievements.md) package:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();

achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

Play Games knows an achievement by its **ID**, unless **Project Settings ▸ Google Play Games ▸ Achievements** gives it the one Play Console made. Where Play Games is the only service, you can also enter Play Console's IDs as the IDs in **Project Settings ▸ Achievements**.

- **Sign-in.** Until Play Games has signed the player in and loaded their achievements, what your game unlocks and counts waits, and is sent then. If the player isn't signed in, the log says so, and the package asks again each time the game comes back to the front, in case they signed in meanwhile. See [Signing in](#signing-in).
- **Steps.** In Play Console, an achievement is incremental, counting steps, or standard. `SetProgress` sets an incremental achievement's steps, and Play Games shows the player how far they are. Give it the same number of steps as its **Steps** in **Project Settings ▸ Achievements**. The log says so where they differ. A standard achievement keeps no count, and its last step unlocks it.
- **What Play Games lacks.** Once the player's achievements are loaded, the log names each achievement of your list whose ID Play Games doesn't have.

## Leaderboards

List the leaderboards in **Project Settings ▸ Leaderboards**, and submit and load scores with the [Leaderboards](../leaderboards/leaderboards.md) package:

```csharp
PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>();

leaderboards.Submit(Leaderboards.HighScore, points);
LeaderboardResult week = await leaderboards.Load(Leaderboards.HighScore, LeaderboardScope.Top, 10, LeaderboardSpan.ThisWeek);
leaderboards.Show(Leaderboards.HighScore);
```

Play Games knows a leaderboard by its **ID**, unless **Project Settings ▸ Google Play Games ▸ Leaderboards** gives it the one Play Console made.

- **Sign-in.** A score submitted before Play Games has signed the player in waits, the best of each leaderboard, and is sent then. Play Games sends scores as it syncs, even after the device was offline. A `Load` made as Play Games signs the player in waits for it, and fails with `NotSignedIn` where the player isn't signed in.
- **Order.** Give each leaderboard the same order in Play Console as its **Order** in **Project Settings ▸ Leaderboards**. The log says so where they differ.
- **Format.** Play Console's format shows the scores. For a **Number**, choose **Numeric**. For **Milliseconds**, choose **Time**, which counts milliseconds. For **Seconds**, choose **Numeric**, as **Time** would read the seconds as milliseconds.
- **Spans.** Play Games keeps daily, weekly and all-time scores of every leaderboard, so every `LeaderboardSpan` loads.
- **Friends.** The first time friends' scores are loaded, Play Games asks the player to share their friends list. `Load` fails with `FriendsNotShared` where they say no.
- **Its own screen.** `Show` opens Play Games' leaderboard screen over the game, of one leaderboard or of all of them.

## In the Scripting API

- [GooglePlayGames](../../api/abyss.googleplaygames.googleplaygames.md): signing the player in.
- [GooglePlayGamesSettings](../../api/abyss.googleplaygames.googleplaygamessettings.md): Project Settings ▸ Google Play Games.

## See also

- [Achievements](../achievements/achievements.md)
- [Leaderboards](../leaderboards/leaderboards.md)
- [Build for Android](../getting-started/build.md#build-for-android)
- [Using packages](../packages/using.md)
