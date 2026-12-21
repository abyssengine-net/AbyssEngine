# Ads

Class in `Abyss.Ads`, from `Abyss.Ads`.

The game's ads, a world service: full-screen ads shown by their slots, a banner, and the player's consent. Got with `world.Services.Get<Ads>()`, where the Ads package is in the game.

```csharp
public sealed class Ads
```

## Remarks

**Loading ahead.** Each full-screen slot of Project Settings \> Ads has an ad loaded for it from the game's start, and again once it was shown or ran out, so [`Ads.Show`](abyss.ads.ads.md#show) shows one at once: [`Ads.IsReady`](abyss.ads.ads.md#isready) says whether one is loaded, to offer a Watch Ad button only then. A load that failed is tried again after 2 seconds, then after twice as long each time, up to about a minute.

**Consent.** Nothing is loaded before the network says ads may be asked of it: where the law needs the player's consent, once they answered its form, which [`Ads.AskConsent`](abyss.ads.ads.md#askconsent) shows, as the game starts unless Project Settings \> Ads says otherwise. [`Ads.PrivacyOptionsNeeded`](abyss.ads.ads.md#privacyoptionsneeded) says when the game must offer a button that opens it again.

**While a full-screen ad shows**, [`Ads.FullScreen`](abyss.ads.ads.md#fullscreen) is true, and the game's sound is muted and put back as it was once the ad closes. The game goes on beneath it: one that should stop pauses itself.

The network is picked as the game starts: Test Ads in the editor, else the one a network's package added for where the game runs. Where none runs, as on a desktop, nothing is shown: [`Ads.Show`](abyss.ads.ads.md#show) fails as [`AdError.NoNetwork`](abyss.ads.aderror.md), and [`Ads.IsReady`](abyss.ads.ads.md#isready) is false. [`Ads.Show`](abyss.ads.ads.md#show), [`Ads.AskConsent`](abyss.ads.ads.md#askconsent) and [`Ads.ShowPrivacyOptions`](abyss.ads.ads.md#showprivacyoptions) can be called from any of the game's code, and run on the engine thread; the rest is read and called on the engine thread, as a system's or a flow's code is.

## Properties

### Network

```csharp
public string? Network { get; }
```

The network ads come from, from the game's start - its plugins' BeforeFirstScene - on: `Test Ads` in the editor; null where none runs.

### FullScreen

```csharp
public bool FullScreen { get; private set; }
```

Whether a full-screen ad shows now, over the game, its sound muted. Engine thread.

### BannerArea

```csharp
public SafeArea BannerArea { get; private set; }
```

What the banner shown covers of the screen: how far in from each edge it reaches, in the screen's logical pixels, the device's safe area beside it included, so each side's inset is the larger of the two. A banner at the bottom is how far up from the bottom edge its top is. [`GameDisplay.SafeArea`](abyss.core.gamedisplay.md#safearea), and the stylesheets' safe area variables, keep clear of it already, so an interface that keeps to the safe area keeps clear of the banner by itself. [`SafeArea.None`](abyss.core.safearea.md#none) while none shows, and until one has loaded. Engine thread.

### PrivacyOptionsNeeded

```csharp
public bool PrivacyOptionsNeeded { get; }
```

Whether the player must be able to change what they answered about consent, where the law asks it: show a Privacy Options button in the game's settings then, which calls [`Ads.ShowPrivacyOptions`](abyss.ads.ads.md#showprivacyoptions). Engine thread.

## Methods

### AddNetwork

```csharp
public void AddNetwork(IAdNetwork network)
```

Gives a network to serve ads where it [`IAdNetwork.RunsHere`](abyss.ads.iadnetwork.md#runshere): what a network's package does as its plugin builds, before the game starts.

**Parameters**

- `network`

**Exceptions**

- `InvalidOperationException`: The game has started, and its network was picked.

### IsReady

```csharp
public bool IsReady(AdSlotKey slot)
```

Whether a full-screen ad is loaded for `slot`, which [`Ads.Show`](abyss.ads.ads.md#show) shows at once: to offer a Watch Ad button only then. False for a slot that isn't full-screen. Engine thread.

**Parameters**

- `slot`

### Show

```csharp
public Task<AdResult> Show(AdSlotKey slot)
```

Shows the full-screen ad loaded for `slot` over the game, the game's sound muted meanwhile, and another loaded after; at once [`AdOutcome.NotReady`](abyss.ads.adoutcome.md) where none is loaded, never a wait in front of the player.

**Parameters**

- `slot`

**Returns** How it ended, once the ad closed: [`AdOutcome.Rewarded`](abyss.ads.adoutcome.md) where a rewarded ad's reward was earned, which is the game's to give then.

### ShowBanner

```csharp
public void ShowBanner(AdSlotKey slot)
```

Shows a banner of `slot` at its edge, over the game, in place of any other shown, until [`Ads.HideBanner`](abyss.ads.ads.md#hidebanner); its place is told by [`Ads.BannerArea`](abyss.ads.ads.md#bannerarea) once it has loaded. The banner shown already is no change, so a game can say it at every frame it should show; a slot that isn't a banner is said in the log. Engine thread.

**Parameters**

- `slot`

### HideBanner

```csharp
public void HideBanner()
```

Takes the banner away; nothing where none shows. Engine thread.

### AskConsent

```csharp
public Task<AdConsent> AskConsent()
```

Asks the player for consent where the law needs it, with the network's own form over the game, and loads ads from then on as they answered; nothing is shown where they answered before, or where it isn't needed. Asked as the game starts, unless Project Settings \> Ads says otherwise: a game that turned that off asks it here, at a moment of its own choosing.

**Returns** What it came to.

### ShowPrivacyOptions

```csharp
public Task ShowPrivacyOptions()
```

Opens the network's form of what the player answered about consent, for them to change it: what a Privacy Options button does, offered while [`Ads.PrivacyOptionsNeeded`](abyss.ads.ads.md#privacyoptionsneeded).

**Returns** Done once the form closes.
