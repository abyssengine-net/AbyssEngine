# Leaderboards

The Leaderboards package submits the player's scores to a game's leaderboards, and loads the best of them, with names and ranks. Your code is the same whichever service keeps them: Steam in a Steam build, Google Play Games on Android, Game Center on iOS, and Test Leaderboards, with made-up rivals, in the editor.

## The Leaderboards package

Leaderboards is the package `abyss.leaderboards`. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)). A service's package, such as [Steam](../steam/steam.md), [Google Play Games](../google-play-games/google-play-games.md) or [Game Center](../game-center/game-center.md), installs it too.

## The list

In **Edit ▸ Project Settings ▸ Leaderboards**, list the game's leaderboards:

| Property | Description |
| --- | --- |
| **Name** | The key your code uses: `BestTime` is `Leaderboards.BestTime`. |
| **ID** | What the services know it by, such as its name in Steamworks, `Best Time`. A service's own page in Project Settings can give it another ID there, such as the ID Play Console made for it. |
| **Order** | Which score is the best: **Higher Is Better** for points, **Lower Is Better** for a time. |
| **Format** | What its scores count, so a service shows them as such: a **Number**, **Seconds** or **Milliseconds**. |

A key you remove from the list stops the build where code still uses it.

## Submitting

```csharp
PlayerLeaderboards leaderboards = world.Services.Get<PlayerLeaderboards>();

leaderboards.Submit(Leaderboards.HighScore, points);
leaderboards.Submit(Leaderboards.BestTime, milliseconds);
```

`Submit` sends a score as the player's. A score counts as its leaderboard's **Format** says: `83456` is 1:23.456 on a leaderboard of **Milliseconds**. The service keeps the player's best, by the leaderboard's **Order**.

Calls are cheap enough to make every frame. A score no better than the best the game submitted to that leaderboard sends nothing. Of what the game submits before it starts, such as in a plugin's `Build`, the best is sent once the service is picked.

`Service` names the service that keeps the leaderboards, and is null where none does.

### Signing in

Steam's player is the one signed in to Steam. Google Play Games and Game Center sign the player in themselves as the game starts, and ask again as the game comes back to the front. Where the player declined Google Play Games' sign-in, the game can show it again with [`SignIn`](../google-play-games/google-play-games.md#signing-in). A score submitted before the player is signed in waits, the best of each leaderboard, and is sent once they are. A `Load` made while the service signs the player in waits for it, and fails with `NotSignedIn` where the player didn't sign in.

## Loading scores

```csharp
LeaderboardResult top = await leaderboards.Load(Leaderboards.BestTime, LeaderboardScope.Top, count: 10);
if (top.Failure is null)
{
    foreach (LeaderboardEntry entry in top.Entries)
    {
        AddRow(entry.Rank, entry.Name, entry.Score, entry.IsPlayer);
    }
}
```

`Load` loads at most `count` scores, from 1 to 100, best first:

| Scope | Scores |
| --- | --- |
| `Top` | The best of all, from rank 1 down. |
| `AroundPlayer` | Those around the player's, with the player in the middle. Where the player has no score yet, the top. |
| `Friends` | The player's friends' and the player's, ranked among themselves from 1. |

A fourth argument picks scores by when they were made:

```csharp
LeaderboardResult week = await leaderboards.Load(Leaderboards.HighScore, LeaderboardScope.Top, 10, LeaderboardSpan.ThisWeek);
```

| Span | Scores |
| --- | --- |
| `AllTime` | Every score, each player's best. The default. |
| `ThisWeek` | This week's: Google Play Games starts its weekly scores again each week, and Game Center has those of the past week. |
| `Today` | Today's: Google Play Games starts its daily scores again each day, and Game Center has those of the past 24 hours. |

Steam keeps no daily or weekly scores, and neither does a recurring leaderboard in App Store Connect, whose scores are its current occurrence's: loading `ThisWeek` or `Today` there fails with `Unsupported`. Test Leaderboards keeps no times, so every span loads the same scores.

To load friends' scores, Google Play Games and Game Center ask the player to share their friends list the first time. Where the player says no, `Load` fails with `FriendsNotShared`.

The result has:

| Property | Description |
| --- | --- |
| `Entries` | The scores, each with its `Rank`, the player's `Name` on the service, the `Score`, and `IsPlayer` for the player's own. |
| `Player` | The player's own score, ranked as the entries are, even where it isn't among them. Null where the player has none. |
| `Total` | How many scores there are in all: on the whole leaderboard, or among the friends. Null where the service doesn't say. |
| `Failure` | Why the scores couldn't be loaded. Null where they were. |

`Load` doesn't throw when the service fails. `Failure.Error` says what kind of failure it was, `Failure.CanRetry` whether trying again later can work, and `Failure.Message` what happened, for the log.

| Error | Cause |
| --- | --- |
| `NoService` | No leaderboard service's package in the game is for this platform. |
| `UnknownLeaderboard` | The leaderboard isn't in the list with an ID, or the service doesn't have it. |
| `NotConnected` | The service can't be reached now, such as with no network. |
| `NotSignedIn` | The player isn't signed in to Google Play Games or Game Center. Loading again once they are can work. |
| `FriendsNotShared` | The player didn't let the game see their friends list. |
| `Unsupported` | The service keeps no scores of that span. |
| `Other` | Something else. |

Call `Load` from a flow, a plugin hook or your UI's code (see [A game's start, flows and services](../scripting/lifecycle.md)). The service is asked on the engine thread between frames. What is still loading when the game stops is let go of.

## The service's own screen

Google Play Games and Game Center have leaderboard screens of their own, which open over the game:

```csharp
if (leaderboards.CanShow)
{
    leaderboards.Show(Leaderboards.HighScore, LeaderboardSpan.ThisWeek);
}
else
{
    OpenScoresScreen();
}
```

`Show()` opens the screen of every leaderboard, and `Show(board)` the screen of one, its span's scores first. `CanShow` is false where the service has no such screen, as Steam doesn't: there, draw the scores `Load` answers yourself. A `Show` that opens nothing says why in the log. In the editor, `Show` opens Test Leaderboards.

## Which service keeps them

| Where the game runs | Service |
| --- | --- |
| Play in the editor | Test Leaderboards, even where a service runs, so Play never changes your account's scores. |
| A built game | The first service whose package is in the game and that runs there: Steam when Steam started the game, Google Play Games on Android, Game Center on iOS. |
| A built game with no service there | None. The log says so, scores submitted are kept nowhere, and `Load` fails with `NoService`. |

## Test Leaderboards

**Window ▸ Leaderboards ▸ Test Leaderboards** lists the leaderboards, with the player's best on each. The log says `Leaderboards.BestTime has a new best, 1:23.456` as one is beaten.

Test Leaderboards keeps the bests in the project's `cache/test-leaderboards.json`, so they last after Stop and after the editor closes, as a service's do. **Reset** forgets one leaderboard's best, to play it again from nothing. **Reset All** forgets them all.

So a leaderboard screen has rows to lay out in Play, each leaderboard has 20 made-up rivals, **Rival 1** to **Rival 20** from the best down. Their scores are spread around the first score the player makes, from half of it to half as much again, so the player starts in their middle and climbs as they improve. Before the player has a score, they're spread around a typical score for the leaderboard's **Format**. Every fourth rival, from **Rival 3**, is a friend. **Reset** makes a leaderboard's rivals again, around the next score.

## Making a service's package

A service's package lists `abyss.leaderboards` in its `dependencies` (see [Making a package](../packages/making.md)), and gives Leaderboards its service when its plugin builds. Its plugin builds after Leaderboards' and before the game's:

```csharp
[assembly: AbyssPlugin<ArcadePlugin>]

public sealed class ArcadePlugin : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.World.Services.Get<PlayerLeaderboards>().AddService(new ArcadeLeaderboards());
}
```

The service implements `ILeaderboardService`:

| Member | What it does |
| --- | --- |
| `Name` | What the service is called, in the log and in `Service`. |
| `RunsHere` | Whether it keeps leaderboards where the game runs, as the game starts. A built game uses the first that does. |
| `CanShow` | Whether it has a leaderboard screen of its own. |
| `Submit` | Submits the player's score, kept where it beats the player's best there. |
| `Load` | Loads the scores of a scope and a span, and answers a failure in the result rather than throwing. A span the service doesn't keep fails with `Unsupported`. |
| `Show` | Opens its own screen of a leaderboard, or of every leaderboard where it is given none. |

Each member gets the leaderboard as a `LeaderboardDefinition`, with its `Id`, `Order` and `Format`; `IsBetter` says which of two scores is the better. Leaderboards calls the service on the engine thread, and calls `Submit` only with a score better than every other the game submitted to that leaderboard as it runs. A service that may only send so often holds the best waiting score of each leaderboard until it may.

## In the Scripting API

- [PlayerLeaderboards](../../api/abyss.leaderboards.playerleaderboards.md): submitting and loading scores.
- [LeaderboardResult](../../api/abyss.leaderboards.leaderboardresult.md): what `Load` loaded.
- [LeaderboardsSettings](../../api/abyss.leaderboards.leaderboardssettings.md): Project Settings ▸ Leaderboards.
- [ILeaderboardService](../../api/abyss.leaderboards.ileaderboardservice.md): what a service implements.

## See also

- [Steam](../steam/steam.md)
- [Google Play Games](../google-play-games/google-play-games.md)
- [Game Center](../game-center/game-center.md)
- [Achievements](../achievements/achievements.md)
- [Using packages](../packages/using.md)
- [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)
