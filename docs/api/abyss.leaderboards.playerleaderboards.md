# PlayerLeaderboards

Class in `Abyss.Leaderboards`, from `Abyss.Leaderboards`.

The game's leaderboards, Project Settings \> Leaderboards by their keys, kept by the service that runs where the game does: Test Leaderboards in the editor, and in a build the first a package added that runs there, such as Steam. The world's service: `world.Services.Get<PlayerLeaderboards>()`.

```csharp
public sealed class PlayerLeaderboards
```

## Remarks

The same calls go to every service, so the game's code is the same on each, with no `#if`. Where no service runs - a web build, a build for a store with none - [`PlayerLeaderboards.Service`](abyss.leaderboards.playerleaderboards.md#service) is null, a score submitted is kept nowhere, and [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) answers [`LeaderboardError.NoService`](abyss.leaderboards.leaderboarderror.md).

A score no better than the best the game submitted to its leaderboard as it runs sends nothing, so a call made every frame costs nothing. Of what the game submits before the service is picked, as its plugins build, the best is sent as soon as it is. [`PlayerLeaderboards.Submit`](abyss.leaderboards.playerleaderboards.md#submit) and [`PlayerLeaderboards.Show`](abyss.leaderboards.playerleaderboards.md#show) are called on the engine thread; [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) from any code of the game's, the service asked on the engine thread.

## Properties

### Service

```csharp
public string? Service { get; }
```

The name of the service that keeps the leaderboards, `Steam`; null before the game starts, or where none runs.

### CanShow

```csharp
public bool CanShow { get; }
```

Whether the service has a leaderboard screen of its own, which [`PlayerLeaderboards.Show`](abyss.leaderboards.playerleaderboards.md#show) opens: Google Play Games and Game Center do, and Test Leaderboards in the editor; Steam doesn't, so a game there draws the scores [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) answers.

## Methods

### AddService

```csharp
public void AddService(ILeaderboardService service)
```

Gives a service to keep leaderboards where it [`ILeaderboardService.RunsHere`](abyss.leaderboards.ileaderboardservice.md#runshere): what a service's package does as its plugin builds. A built game uses the first given that runs where it does.

**Parameters**

- `service`: The service.

### Submit

```csharp
public void Submit(LeaderboardKey board, long score)
```

Submits `score` as the player's on `board`; nothing where it is no better than the best the game submitted there as it runs. The service keeps the player's best of every run.

**Parameters**

- `board`: The leaderboard: `Leaderboards.BestTime`.
- `score`: The score, counted as the leaderboard's [`LeaderboardDefinition.Format`](abyss.leaderboards.leaderboarddefinition.md#format) says: points, seconds or milliseconds.

### Load

```csharp
public Task<LeaderboardResult> Load(LeaderboardKey board, LeaderboardScope scope, int count, LeaderboardSpan span = AllTime)
```

Loads at most `count` scores of `board`, best first, with the player's own: the top ones, the ones around the player's, or the friends'. A failure is answered as the result's [`LeaderboardResult.Failure`](abyss.leaderboards.leaderboardresult.md#failure), not thrown.

**Parameters**

- `board`: The leaderboard: `Leaderboards.BestTime`.
- `scope`: Whose scores: the top ones, the ones around the player's, or the friends'.
- `count`: The most scores to load, from 1 to [`PlayerLeaderboards.MostEntries`](abyss.leaderboards.playerleaderboards.md#mostentries).
- `span`: Which scores, by when they were made: every one, this week's or today's. A service that keeps no daily or weekly scores, Steam, answers [`LeaderboardError.Unsupported`](abyss.leaderboards.leaderboarderror.md) for those.

**Exceptions**

- `ArgumentOutOfRangeException`: `count` is not from 1 to [`PlayerLeaderboards.MostEntries`](abyss.leaderboards.playerleaderboards.md#mostentries).

### Show

```csharp
public void Show()
```

Opens the service's own screen of every leaderboard over the game, where it [`PlayerLeaderboards.CanShow`](abyss.leaderboards.playerleaderboards.md#canshow); the log says why where it doesn't.

### Show

```csharp
public void Show(LeaderboardKey board, LeaderboardSpan span = AllTime)
```

Opens the service's own screen of `board` over the game, where it [`PlayerLeaderboards.CanShow`](abyss.leaderboards.playerleaderboards.md#canshow); the log says why where it doesn't.

**Parameters**

- `board`: The leaderboard: `Leaderboards.BestTime`.
- `span`: Which of its scores the screen shows first, by when they were made.

## Constants

### MostEntries

```csharp
public const int MostEntries = 100
```

The most scores one [`PlayerLeaderboards.Load`](abyss.leaderboards.playerleaderboards.md#load) loads.
