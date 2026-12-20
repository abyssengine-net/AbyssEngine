# GooglePlayGames

Class in `Abyss.GooglePlayGames`, from `Abyss.GooglePlayGames`.

Google Play Games as the game plays, on Android: whether the player is signed in, and a sign-in the game asks for. The world's service: `world.Services.Get<GooglePlayGames>()`. The game's achievements are `PlayerAchievements`' and its leaderboards `PlayerLeaderboards`', which Play Games keeps in a build, each by its ID in Play Console: its ID unless Project Settings \> Google Play Games gives it another.

```csharp
public sealed class GooglePlayGames
```

## Remarks

Play Games signs the player in as the game starts. Until it has, and has loaded the player's achievements, what the game unlocks, counts and submits waits, and is sent then; where the player isn't signed in, it is asked again as the game comes back to the front, as the player may have signed in meanwhile. A player who declined is asked again only by [`GooglePlayGames.SignIn`](abyss.googleplaygames.googleplaygames.md#signin), such as from a button the game shows where [`GooglePlayGames.SignedIn`](abyss.googleplaygames.googleplaygames.md#signedin) is false.

Play Console says whether an achievement is incremental, counting its steps, or standard. An incremental one is unlocked by setting its last step, and an achievement standard there keeps no count. An ID Play Games doesn't have, and steps not as many as Play Console's, are said once in the log.

A score submitted before the player is signed in waits, only the best of each leaderboard, and is sent then; Play Games sends it as it syncs, even after the device was offline. Play Games loads 25 scores at a time, so the package loads page after page, and ranks friends' scores among the friends as it reads them, as Play Games doesn't say how it ranks them. A load made as Play Games signs the player in waits for its answer.

Where the game runs without Play Games - in the editor, or off Android - [`GooglePlayGames.RunsHere`](abyss.googleplaygames.googleplaygames.md#runshere) is false, and [`GooglePlayGames.SignIn`](abyss.googleplaygames.googleplaygames.md#signin) answers false and asks nothing, so the same code runs everywhere.

## Properties

### RunsHere

```csharp
public bool RunsHere { get; }
```

Whether Play Games runs where the game does: in a build on Android, not in the editor.

### SignedIn

```csharp
public bool SignedIn { get; private set; }
```

Whether Play Games has said the player is signed in: false until it has, as the game starts, and where they declined.

## Methods

### SignIn

```csharp
public Task<bool> SignIn()
```

Shows Play Games' sign-in over the game, where the player isn't signed in, such as after they declined it as the game started; once they sign in, what waited for them is sent. Answers whether they are signed in.

**Returns** Whether the player is signed in once Play Games' sign-in closes; false at once where [`GooglePlayGames.RunsHere`](abyss.googleplaygames.googleplaygames.md#runshere) is false.
