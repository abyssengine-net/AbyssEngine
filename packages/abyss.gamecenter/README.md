# Game Center

Game Center for AbyssEngine games built for iOS: the player signed in by GameKit as the game starts,
and the game's achievements kept there, with Game Center's own banners.

The game's achievements are those of Project Settings > Achievements, which Game Center keeps in a
build through the Achievements package, each by its achievement ID in App Store Connect: the
achievement's ID, unless Project Settings > Game Center lists another by its key. The game's code is
the same as for every other service:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();
achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

What the game unlocks and counts before GameKit has signed the player in and loaded their
achievements waits, and is sent then. Game Center keeps a whole percent of each achievement, so
`SetProgress` reports the steps as a percent of the achievement's Steps, rounded down. Play in the
editor keeps the achievements in the editor's Test Achievements, never in a player's Game Center.

A build for iOS is signed with the Game Center capability, `com.apple.developer.game-center`.

© Null Software LLC, 2026. MIT OR Apache-2.0.
