# Google Play Games

Google Play Games Services for AbyssEngine games built for Android: the player signed in by Play
Games as the game starts, and the game's achievements and leaderboards kept there, with Play Games'
own popups and leaderboard screens.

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
achievements waits, and is sent then. Where the player declined the sign-in, the game can show it
again, such as from a button: `await world.Services.Get<GooglePlayGames>().SignIn()`. An achievement incremental in Play Console counts the steps
`SetProgress` gives; a standard one keeps no count. Play in the editor keeps the achievements in the
editor's Test Achievements, never in a player's Play Games.

The game's leaderboards are those of Project Settings > Leaderboards, kept through the Leaderboards
package, each by the ID Play Console made, listed in Project Settings > Google Play Games:

```csharp
PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>();
leaderboards.Submit(Leaderboards.HighScore, points);
LeaderboardResult week = await leaderboards.Load(Leaderboards.HighScore, LeaderboardScope.Top, 10, LeaderboardSpan.ThisWeek);
leaderboards.Show(Leaderboards.HighScore);
```

A score submitted before the player is signed in waits, the best of each leaderboard. Play Games keeps
daily, weekly and all-time scores, asks the player to share their friends list before friends' scores
load, and opens its own leaderboard screen with `Show`.

The package's Android code uses Google's Play Games Services v2 library,
`com.google.android.gms:play-services-games-v2`.

© Null Software LLC, 2026. MIT OR Apache-2.0.
