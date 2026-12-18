# GameAnalyticsSettings

Class in `Abyss.Analytics.GameAnalytics`, from `Abyss.Analytics.GameAnalytics`.

The keys the game sends to GameAnalytics with: Project Settings \> Analytics \> GameAnalytics, kept in `settings/analytics-gameanalytics.json`.

```csharp
public sealed class GameAnalyticsSettings
```

## Properties

### Keys

```csharp
public List<GameAnalyticsKeys> Keys { get; set; }
```

The keys of each platform's game in GameAnalytics; a platform not listed sends nothing to it.
