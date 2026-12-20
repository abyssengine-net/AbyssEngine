# GooglePlayGamesPlugin

Class in `Abyss.GooglePlayGames`, from `Abyss.GooglePlayGames`.

Google Play Games as a plugin: the world's [`GooglePlayGames`](abyss.googleplaygames.googleplaygames.md), added to Achievements and Leaderboards as a service of a game built for Android, which asks Play Games whether the player is signed in and for their achievements as the game starts, and as it comes back to the front until it has them. In the editor, Test Achievements and Test Leaderboards keep them.

```csharp
public sealed class GooglePlayGamesPlugin : IPlugin
```

## Constructors

### GooglePlayGamesPlugin

```csharp
public GooglePlayGamesPlugin()
```

Play Games through the package's Java, on Android.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
