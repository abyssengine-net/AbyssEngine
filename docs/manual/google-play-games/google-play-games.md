# Google Play Games

The **Google Play Games** package keeps a game's [achievements](../achievements/achievements.md) in Google Play Games Services, in a game built for Android. Play Games signs the player in as the game starts, and shows its own popup as an achievement unlocks. Your code is the same as in the editor, where Test Achievements keeps them.

## Set it up

1. Add **Google Play Games** in the Package Manager. It adds Achievements too.
2. In Play Console, set up Play Games Services for the app with the same **Package Name** as **Player ▸ Android**.
3. Add an Android credential with that package name and the SHA-1 fingerprint of the key the app is signed with. For an app Google Play delivers, that's the app signing key on Play Console's **App integrity** page. For one you install yourself, it's your own release key. Play Games signs no one in to an app whose key it doesn't know.
4. Create the achievements in Play Console. Play Console makes each one's ID, such as `CgkI0vPx1tUWEAIQAQ`.
5. In **Edit ▸ Project Settings ▸ Google Play Games**, enter the **Project ID** shown under the game's name on Play Console's **Configuration** page, and list each achievement's ID.
6. Add your Google account as a tester. Until you publish Play Games Services, only testers can sign in.

Build for Android and play. The log says `Google Play Games has the player's 5 achievements of the game` once they're loaded.

| Property | Description |
| --- | --- |
| **Project ID** | The game's project ID in Play Console, such as `1234567890`. A build for Android needs it. |
| **Achievements** | The **ID** Play Console made for an achievement, where it isn't the achievement's **ID** in **Project Settings ▸ Achievements**. |

## Achievements

List the achievements in **Project Settings ▸ Achievements**, and unlock them with the [Achievements](../achievements/achievements.md) package:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();

achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

Play Games knows an achievement by its **ID**, unless **Project Settings ▸ Google Play Games ▸ Achievements** gives it the one Play Console made. Where Play Games is the only service, you can also enter Play Console's IDs as the IDs in **Project Settings ▸ Achievements**.

- **Sign-in.** Until Play Games has signed the player in and loaded their achievements, what your game unlocks and counts waits, and is sent then. If the player isn't signed in, the log says so, and the package asks again each time the game comes back to the front.
- **Steps.** In Play Console, an achievement is incremental, counting steps, or standard. `SetProgress` sets an incremental achievement's steps, and Play Games shows the player how far they are. Give it the same number of steps as its **Steps** in **Project Settings ▸ Achievements**. The log says so where they differ. A standard achievement keeps no count, and its last step unlocks it.
- **What Play Games lacks.** Once the player's achievements are loaded, the log names each achievement of your list whose ID Play Games doesn't have.

## In the Scripting API

- [GooglePlayGamesSettings](../../api/abyss.googleplaygames.googleplaygamessettings.md): Project Settings ▸ Google Play Games.

## See also

- [Achievements](../achievements/achievements.md)
- [Build for Android](../getting-started/build.md#build-for-android)
- [Using packages](../packages/using.md)
