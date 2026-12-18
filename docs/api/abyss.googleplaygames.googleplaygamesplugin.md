# GooglePlayGamesPlugin

Class in `Abyss.GooglePlayGames`, from `Abyss.GooglePlayGames`.

Google Play Games as a plugin: added to Achievements as a service of a game built for Android, which asks Play Games for the player's achievements as the game starts, and as it comes back to the front until it has them. In the editor, Test Achievements keeps them.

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
