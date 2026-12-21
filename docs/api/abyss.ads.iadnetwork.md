# IAdNetwork

Interface in `Abyss.Ads`, from `Abyss.Ads`.

A network that serves a game's ads: what a network's package gives [`Ads.AddNetwork`](abyss.ads.ads.md#addnetwork) as its plugin builds. The game never calls it; [`Ads`](abyss.ads.ads.md) does, on the engine thread.

```csharp
public interface IAdNetwork
```

## Remarks

[`Ads`](abyss.ads.ads.md) decides what is asked and when: a full-screen ad loaded for each slot ahead and again after it was shown, a load that failed tried again later, nothing loaded before [`IAdNetwork.CanRequestAds`](abyss.ads.iadnetwork.md#canrequestads), and the game's sound muted while a full-screen ad shows. A network reports what went wrong as an [`AdFailure`](abyss.ads.adfailure.md) rather than throwing; one that throws is taken as [`AdError.Other`](abyss.ads.aderror.md).

`stopping` is cancelled as the game stops, or where what it asks is no longer wanted, as a banner the game hid while it loaded: what waits on it is let go of, and nothing is shown.

## Properties

### Name

```csharp
string Name { get; }
```

What it is called, in the log: `Test Ads`.

### RunsHere

```csharp
bool RunsHere { get; }
```

Whether it serves ads where the game runs now: a phone network on its own phones only.

### LoadedAdLifetime

```csharp
TimeSpan? LoadedAdLifetime { get; }
```

How long an ad it loaded can be shown for, after which it is loaded again: an hour for AdMob's. Null for as long as the game runs.

### CanRequestAds

```csharp
bool CanRequestAds { get; }
```

Whether ads may be asked of it now: the player's consent answered, now or before, or not needed where they are. Read after [`Start`](abyss.ads.iadnetwork.md#start), [`AskConsent`](abyss.ads.iadnetwork.md#askconsent) and [`ShowPrivacyOptions`](abyss.ads.iadnetwork.md#showprivacyoptions).

### PrivacyOptionsNeeded

```csharp
bool PrivacyOptionsNeeded { get; }
```

Whether the player must be able to change what they answered, where the law asks it, from a button of the game's: what [`ShowPrivacyOptions`](abyss.ads.iadnetwork.md#showprivacyoptions) opens.

## Methods

### Start

```csharp
Task<AdFailure?> Start(AdNetworkSetup setup, IAdNetworkEvents events, CancellationToken stopping)
```

Starts the network for `setup`'s slots, before anything else is asked of it; `events` is told what happens between calls until `stopping`.

**Parameters**

- `setup`
- `events`
- `stopping`

**Returns** Null where it started; why not, where it didn't, after which nothing more is asked of it as the game runs.

### AskConsent

```csharp
Task<AdConsent> AskConsent(CancellationToken stopping)
```

Asks the player for consent where the law needs it, with the network's own form, shown over the game; nothing where they answered before, or it isn't needed where they are.

**Parameters**

- `stopping`

**Returns** What it came to.

### ShowPrivacyOptions

```csharp
Task ShowPrivacyOptions(CancellationToken stopping)
```

Opens the network's form of what the player answered, for them to change it, over the game; done once it closes.

**Parameters**

- `stopping`

### Load

```csharp
Task<AdFailure?> Load(AdNetworkSlot slot, CancellationToken stopping)
```

Loads an ad for a full-screen `slot`, held until it is shown.

**Parameters**

- `slot`
- `stopping`

**Returns** Null where one is loaded; why not, where none is.

### Show

```csharp
Task<AdResult> Show(AdNetworkSlot slot, CancellationToken stopping)
```

Shows the ad loaded for `slot` over the game, as soon as it is asked; done once it closes, with [`AdOutcome.Rewarded`](abyss.ads.adoutcome.md) where a rewarded ad's reward was earned. [`AdOutcome.NotReady`](abyss.ads.adoutcome.md) where it holds none after all, as one that ran out.

**Parameters**

- `slot`
- `stopping`

### ShowBanner

```csharp
Task<AdFailure?> ShowBanner(AdNetworkSlot slot, CancellationToken stopping)
```

Loads a banner for `slot` and shows it at its edge, in place of any shown, refreshing it as the network does; done once it shows. What it covers is told to [`IAdNetworkEvents.BannerMoved`](abyss.ads.iadnetworkevents.md#bannermoved).

**Parameters**

- `slot`
- `stopping`

**Returns** Null where it shows; why not, where it doesn't.

### HideBanner

```csharp
void HideBanner()
```

Takes the banner away, and tells [`IAdNetworkEvents.BannerMoved`](abyss.ads.iadnetworkevents.md#bannermoved) it covers nothing.
