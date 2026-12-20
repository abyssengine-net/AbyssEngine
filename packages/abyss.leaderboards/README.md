# Leaderboards

Leaderboards for AbyssEngine games: scores submitted and loaded with the same code whichever service
keeps them, such as Steam.

The leaderboards are listed in Project Settings > Leaderboards, each with the ID the services know it
by, which score is the best and what its scores count, and the game's code names each by a key:

```csharp
PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>();
leaderboards.Submit(Leaderboards.BestTime, milliseconds);
LeaderboardResult top = await leaderboards.Load(Leaderboards.BestTime, LeaderboardScope.Top, count: 10);
```

A score no better than the best the game submitted sends nothing, so a call made every frame costs
nothing. `Load` answers with the scores, best first, and the player's own, or with why it couldn't.
In the editor the game's leaderboards are kept by Test Leaderboards, whose window shows the player's
best on each and resets it, and which gives each leaderboard made-up rivals, so a leaderboard screen
has rows in Play. A built game uses the service a package adds for where it runs, such as Steam's. A
service's package implements `ILeaderboardService` and gives it to `PlayerLeaderboards.AddService` as
its plugin builds.

© Null Software LLC, 2026. MIT OR Apache-2.0.
