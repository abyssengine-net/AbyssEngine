# ILeaderboardService

Interface in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

A service that keeps the game's leaderboards, such as Steam: what a service's package gives [`PlayerLeaderboards.AddService`](abyss.leaderboards.playerleaderboards.md#addservice) as its plugin builds.

```csharp
public interface ILeaderboardService
```

## Remarks

[`PlayerLeaderboards`](abyss.leaderboards.playerleaderboards.md) decides what is sent: only a score better than every other the game submitted to its leaderboard as it runs, and of what the game submitted before the service was picked, the best, as soon as it is. A service keeps the player's best on its own side too, so a score no better than one kept there from an earlier run changes nothing, and sends on its own when it can: one that may only send so often holds the best waiting score of each leaderboard until it may.

Its members are called on the engine thread, one at a time, and none may wait; the task [`Load`](abyss.leaderboards.ileaderboardservice.md#load) returns may finish on any thread.

## Properties

### Name

```csharp
string Name { get; }
```

What it is called, in the log: `Steam`.

### RunsHere

```csharp
bool RunsHere { get; }
```

Whether it keeps leaderboards where the game runs, as the game starts: false where it has no way to, such as Steam not running.

## Methods

### Submit

```csharp
void Submit(LeaderboardDefinition board, long score)
```

Submits `score` as the player's on `board`, kept where it beats the player's best there.

**Parameters**

- `board`: The leaderboard, as Project Settings \> Leaderboards lists it.
- `score`: The score.

### Load

```csharp
Task<LeaderboardResult> Load(LeaderboardDefinition board, LeaderboardScope scope, int count, CancellationToken stopping)
```

Loads at most `count` scores of `board`, best first, ranked as `scope` says, with the player's own; a failure is answered as the result's [`LeaderboardResult.Failure`](abyss.leaderboards.leaderboardresult.md#failure), not thrown.

**Parameters**

- `board`: The leaderboard, as Project Settings \> Leaderboards lists it.
- `scope`: Whose scores: the top ones, the ones around the player's, or the friends'.
- `count`: The most scores to load, from 1 to [`PlayerLeaderboards.MostEntries`](abyss.leaderboards.playerleaderboards.md#mostentries).
- `stopping`: Cancelled as the game stops, when what is being loaded is let go of.
