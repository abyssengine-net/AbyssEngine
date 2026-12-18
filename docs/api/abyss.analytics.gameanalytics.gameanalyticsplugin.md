# GameAnalyticsPlugin

Class in `Abyss.Analytics.GameAnalytics`, from `Abyss.Analytics.GameAnalytics`.

GameAnalytics as a service of Analytics: added as the game's plugins build, with the keys of Project Settings \> Analytics \> GameAnalytics for the platform the game runs on, and stepped each frame, which writes what waits and sends it once it is time.

```csharp
public sealed class GameAnalyticsPlugin : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### Stopping

```csharp
public void Stopping(World world)
```

Sends what waits, waiting a little for it where the platform lets the game wait.

**Parameters**

- `world`: The world, as the game left it.
