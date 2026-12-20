# GameCenterPlugin

Class in `Abyss.GameCenter`, from `Abyss.GameCenter`.

Game Center as a plugin: added to Achievements and Leaderboards as a service of a game built for iOS, which has GameKit sign the player in as the game starts. In the editor, Test Achievements and Test Leaderboards keep them.

```csharp
public sealed class GameCenterPlugin : IPlugin
```

## Constructors

### GameCenterPlugin

```csharp
public GameCenterPlugin()
```

Game Center through the package's Swift, on an iPhone or an iPad.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`
