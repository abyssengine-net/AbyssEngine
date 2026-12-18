# Google Play Games

Google Play Games Services for AbyssEngine games built for Android: the player signed in by Play
Games as the game starts, and the game's achievements kept there, with Play Games' own popups.

The game's achievements are those of Project Settings > Achievements, which Play Games keeps in a
build through the Achievements package. Play Console makes each achievement's ID itself, such as
`CgkI0vPx1tUWEAIQAQ`: Project Settings > Google Play Games lists those IDs by each achievement's key,
beside the game's project ID, which a build for Android puts in the app's manifest. The game's code is
the same as for every other service:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();
achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

What the game unlocks and counts before Play Games has signed the player in and loaded their
achievements waits, and is sent then. An achievement incremental in Play Console counts the steps
`SetProgress` gives; a standard one keeps no count. Play in the editor keeps the achievements in the
editor's Test Achievements, never in a player's Play Games.

The package's Android code uses Google's Play Games Services v2 library,
`com.google.android.gms:play-services-games-v2`.

© Null Software LLC, 2026. MIT OR Apache-2.0.
