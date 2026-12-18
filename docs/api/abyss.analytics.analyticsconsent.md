# AnalyticsConsent

Enum in `Abyss.Analytics`, from `Abyss.Analytics`.

The player's answer to whether the game may send analytics about how they play.

```csharp
public enum AnalyticsConsent
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Unknown` | 0 | Not asked yet. With Wait for Consent on, events wait in memory until the player answers. |
| `Granted` | 1 | Yes: events are sent. |
| `Denied` | 2 | No: nothing is sent, and what was kept of the player is forgotten. |
