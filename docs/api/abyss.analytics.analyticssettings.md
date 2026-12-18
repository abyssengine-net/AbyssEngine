# AnalyticsSettings

Class in `Abyss.Analytics`, from `Abyss.Analytics`.

How the game's events are sent, Project Settings \> Analytics: whether the player is asked first, and whether Play in the editor sends too. Kept in `settings/analytics.json`, which a built game carries. A service's own settings are pages under it, in its own package.

```csharp
public sealed class AnalyticsSettings
```

## Properties

### WaitForConsent

```csharp
public bool WaitForConsent { get; set; }
```

Whether nothing is sent until the game sets [`Analytics.Consent`](abyss.analytics.analytics.md#consent): on, the events wait in memory until the player says yes, and are dropped if they say no. On by default.

### SendInEditor

```csharp
public bool SendInEditor { get; set; }
```

Whether Play in the editor sends to the services too, to try them; off, only the Console shows each event.
