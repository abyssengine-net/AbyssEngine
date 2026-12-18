# GameAnalyticsKeys

Class in `Abyss.Analytics.GameAnalytics`, from `Abyss.Analytics.GameAnalytics`.

The keys of one platform's game in GameAnalytics.

```csharp
public sealed class GameAnalyticsKeys
```

## Properties

### Platform

```csharp
public GameAnalyticsPlatform Platform { get; set; }
```

The platform the game sends from with these keys.

### GameKey

```csharp
public string GameKey { get; set; }
```

The game's key in GameAnalytics: 32 letters and digits.

### SecretKey

```csharp
public string SecretKey { get; set; }
```

The game's secret key in GameAnalytics, which signs what is sent: 40 letters and digits.
