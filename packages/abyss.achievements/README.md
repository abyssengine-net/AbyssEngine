# Achievements

Achievements for AbyssEngine games: unlocked and counted with the same code whichever service keeps
them, such as Steam.

The achievements are listed in Project Settings > Achievements, each with the ID the services know it
by unless a service's own page gives it another, and the game's code names each by a key:

```csharp
PlayerAchievements achievements = world.Services.Get<PlayerAchievements>();
achievements.Unlock(Achievements.FirstWin);
achievements.SetProgress(Achievements.Collector, coins);
```

Calls are cheap enough to make every frame: an achievement unlocked once, or a count the same as the
last, sends nothing. In the editor the game's achievements are kept by Test Achievements, whose window
shows each and locks it again to try it once more. A built game uses the service a package adds for
where it runs, such as Steam's. A service's package implements `IAchievementService` and gives it to
`PlayerAchievements.AddService` as its plugin builds.

© Null Software LLC, 2026. MIT OR Apache-2.0.
