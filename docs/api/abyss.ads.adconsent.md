# AdConsent

Enum in `Abyss.Ads`, from `Abyss.Ads`.

What asking the player for consent came to: [`Ads.AskConsent`](abyss.ads.ads.md#askconsent).

```csharp
public enum AdConsent
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NotNeeded` | 0 | The law asks no consent of the player where they are, or no network runs here; ads are loaded. |
| `Answered` | 1 | The player answered the network's form, now or before: whatever they chose, ads are loaded as they chose, personalized or not. |
| `NotAsked` | 2 | It couldn't be asked, such as with no connection; the log says why. Where the law needs it, no ad is loaded until it is asked again and answered. |
