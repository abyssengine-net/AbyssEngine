# AdError

Enum in `Abyss.Ads`, from `Abyss.Ads`.

What kind of thing kept an ad from being loaded or shown.

```csharp
public enum AdError
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `NoNetwork` | 0 | No ad network runs where the game does: no network's package in the game is for this platform, as on a desktop. |
| `NotConnected` | 1 | The network can't be reached now: no connection. Trying again later can work. |
| `NoFill` | 2 | The network had no ad for the slot now. Trying again later can work. |
| `UnknownSlot` | 3 | The slot isn't in Project Settings \> Ads, or isn't of the kind asked: a banner given to [`Ads.Show`](abyss.ads.ads.md#show). |
| `Busy` | 4 | Another full-screen ad is showing. |
| `ShowFailed` | 5 | The network had an ad loaded and couldn't show it. |
| `Other` | 6 | Something else; the message says what. |
