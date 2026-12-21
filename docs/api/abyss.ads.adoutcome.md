# AdOutcome

Enum in `Abyss.Ads`, from `Abyss.Ads`.

How an [`Ads.Show`](abyss.ads.ads.md#show) ended.

```csharp
public enum AdOutcome
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Shown` | 0 | The ad was shown and closed: an interstitial, or a rewarded ad closed before its reward was earned. |
| `Rewarded` | 1 | A rewarded ad was watched far enough to earn its reward, as the network says: give it. |
| `NotReady` | 2 | No ad was loaded for the slot, so none was shown: the network had none to give it, one is still loading, or the player's consent isn't answered yet. [`Ads.IsReady`](abyss.ads.ads.md#isready) says beforehand. |
| `Failed` | 3 | It could not be shown; [`AdResult.Failure`](abyss.ads.adresult.md#failure) says why. |
