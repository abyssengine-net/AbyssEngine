# AnalyticsPlugin

Class in `Abyss.Analytics`, from `Abyss.Analytics`.

Analytics as a plugin: the [`Analytics`](abyss.analytics.analytics.md) service, made each time the game plays from Project Settings \> Analytics, started as the game starts, told as it goes to the background and comes back, and stopped as it stops.

```csharp
public sealed class AnalyticsPlugin : IPlugin
```

## Remarks

It is built before the plugins of the packages that need it, a service's, and before the game's own, so each finds the service as it builds: a service's package to add itself, the game to send.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### BeforeFirstScene

```csharp
public Task BeforeFirstScene(GameStart start)
```

Starts sending, once every plugin has built and added its service, before the game's own start runs.

**Parameters**

- `start`: The game starting.

### Stopping

```csharp
public void Stopping(World world)
```

Ends the session, and has the services send what they keep.

**Parameters**

- `world`: The world, as the game left it.
