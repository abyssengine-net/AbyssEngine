# Ads

The Ads package shows ads in a game: a banner over the game, full-screen ads between levels, and rewarded ads the player chooses to watch for a reward. Your code shows a slot by its name, and is the same whichever ad network serves the ads.

## The Ads package

Ads is the package `abyss.ads`. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)).

In the editor, the game's ads come from [Test Ads](test-ads.md), which draws stand-ins over the **Game** view. A built game shows them from an ad network's package that runs on its platform, such as [AdMob](admob.md) on Android and iOS. Where none does, as on a desktop, no ad is shown.

## Slots

In **Edit ▸ Project Settings ▸ Ads**, list the places the game shows ads:

| Property | Description |
| --- | --- |
| **Name** | The key your code uses: `ExtraLife` is `AdSlots.ExtraLife`. |
| **Kind** | **Banner**, **Interstitial** or **Rewarded**. |
| **Edge** | Where a banner shows: at the **Bottom** of the screen or the **Top**, inside the safe area. |

| Kind | For |
| --- | --- |
| Banner | A strip at the top or the bottom of the screen, over the game, which the network refreshes by itself. |
| Interstitial | A full-screen ad between two parts of the game, such as two levels. The player closes it. |
| Rewarded | A full-screen ad the player chooses to watch for a reward, such as an extra life. |

The list gives your code a key for each slot, so a typo fails the build. Nothing here belongs to one network: a network's package keeps what only it needs, such as each slot's id in its console, on a settings page of its own.

| Setting | Description |
| --- | --- |
| **Ask Consent At Start** | Asks the player for consent as the game starts, where the law needs it. On by default. See [Consent](#consent). |
| **Made For Children** | The game is made for children. Every network is told so, and shows only ads fit for them, as Google Play's Families policy and the US's COPPA require. |

## Full-screen ads

```csharp
Ads ads = world.Services.Get<Ads>();
AdResult result = await ads.Show(AdSlots.ExtraLife);
if (result.Rewarded)
{
    lives++;
}
```

An ad is loaded for each full-screen slot as the game starts, and again once it was shown, so `Show` shows one at once. Where none is loaded, `Show` returns `NotReady` straight away rather than making the player wait. `IsReady` says beforehand whether one is loaded:

```csharp
bool offer = ads.IsReady(AdSlots.ExtraLife);   // show the Watch Ad button only then
```

| Outcome | Meaning |
| --- | --- |
| `Shown` | Shown and closed. A rewarded ad closed before its end earns nothing. |
| `Rewarded` | A rewarded ad was watched far enough to earn its reward. Give it. |
| `NotReady` | None was loaded: the network had none to give, one is still loading, or the player hasn't answered consent yet. |
| `Failed` | `Failure` says why. |

`Show` doesn't throw when an ad fails. `Failure.Error` says what kind of failure it was, and `Failure.Message` what happened, for the log.

| Error | Cause |
| --- | --- |
| `NoNetwork` | No ad network's package in the game runs on this platform. |
| `NotConnected` | The network can't be reached now, such as with no connection. |
| `NoFill` | The network had no ad for the slot. |
| `UnknownSlot` | The slot isn't in Project Settings ▸ Ads, or is a banner, which `ShowBanner` shows. |
| `Busy` | Another full-screen ad is showing. |
| `ShowFailed` | The network had an ad loaded and couldn't show it. |
| `Other` | Something else. |

A load that fails is tried again after 2 seconds, then after twice as long each time, up to about a minute. The log says so once, until one loads. An ad held loaded longer than the network allows is loaded again.

While a full-screen ad shows, `FullScreen` is true, and the game's sound is muted. It's put back as it was once the ad closes. The game keeps running beneath the ad: if it should stop meanwhile, check `FullScreen` and pause it.

## Banners

```csharp
ads.ShowBanner(AdSlots.Bottom);
// ...
ads.HideBanner();
```

The banner shows until `HideBanner`. `ShowBanner` with the banner already shown changes nothing, so you can call it every frame the banner should show. Another slot's banner takes its place.

A banner covers the game where it shows, and the [safe area](../ui/style-sheets.md#the-safe-area) grows by it: UI kept in the safe area, by `env(safe-area-inset-bottom)` or `Display.SafeArea`, stays clear of the banner with nothing more to do. `BannerArea` says how far in from each edge the banner reaches, in the screen's logical pixels as `Display.SafeArea` is, the safe area beside it included. It's `SafeArea.None` while no banner shows, and until the banner has loaded.

## Consent

Where the law needs the player's consent, as in the European Economic Area, the UK and Switzerland, the network asks for it with its own form, and no ad is loaded before the player answers. The form is shown once; the network remembers the answer.

With **Ask Consent At Start** on, the form is shown as the game starts, where it's needed. Turn it off to ask at a moment of your own choosing, such as after the tutorial:

```csharp
AdConsent consent = await ads.AskConsent();
```

Until then, no ad loads where consent is needed. Where it isn't, ads load from the start.

The law also lets the player change their answer. While `PrivacyOptionsNeeded` is true, show a **Privacy Options** button in your settings menu that calls:

```csharp
await ads.ShowPrivacyOptions();
```

Call `Show`, `AskConsent` and `ShowPrivacyOptions` from a flow, a plugin hook or your UI's code (see [A game's start, flows and services](../scripting/lifecycle.md)). They run on the engine thread between frames. The rest are read and called on the engine thread, as a system's code is.

## Which network serves them

| Where the game runs | Network |
| --- | --- |
| Play in the editor | Test Ads, even where a network runs, so Play never asks a real network for an ad. |
| A built game | The first network whose package is in the game and that runs there. |
| A built game with no network there | None. The log says so, `Show` fails with `NoNetwork`, and `IsReady` is false. |

`Network` says which it is.

## Making a network's package

A network's package lists `abyss.ads` in its `dependencies` (see [Making a package](../packages/making.md)), and gives Ads its network when its plugin builds. Its plugin builds after Ads' and before the game's:

```csharp
[assembly: AbyssPlugin<SkyAdsPlugin>]

public sealed class SkyAdsPlugin : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.World.Services.Get<Ads>().AddNetwork(new SkyAdsNetwork());
}
```

The network implements `IAdNetwork`:

| Member | What it does |
| --- | --- |
| `Name` | What the network is called, in the log and in `Network`. |
| `RunsHere` | Whether it serves ads where the game runs. A built game uses the first that does. |
| `LoadedAdLifetime` | How long a loaded ad can be shown for, after which it's loaded again. |
| `CanRequestAds` | Whether ads may be asked of it now: consent answered, or not needed. |
| `PrivacyOptionsNeeded` | Whether the player must be able to change their answer. |
| `Start` | Starts the network with the slots and **Made For Children**, before anything else is asked of it. |
| `AskConsent` | Shows its consent form where it's needed and not yet answered. |
| `ShowPrivacyOptions` | Opens its form again, for the player to change their answer. |
| `Load` | Loads a full-screen slot's ad, held until it's shown. |
| `Show` | Shows the loaded ad over the game, done once it closes. |
| `ShowBanner` and `HideBanner` | Show a slot's banner at its edge, and take it away. What it covers is told to `IAdNetworkEvents.BannerMoved`, and the package grows the safe area by it. |

Ads decides what is asked and when: it loads ahead, tries a failed load again later, loads nothing before `CanRequestAds`, and mutes the game while an ad shows. It calls the network on the engine thread. A network answers a failure as an `AdFailure` rather than throwing.

## In the Scripting API

- [Ads](../../api/abyss.ads.ads.md): showing ads, banners and consent.
- [AdResult](../../api/abyss.ads.adresult.md) and [AdFailure](../../api/abyss.ads.adfailure.md): how a `Show` ended.
- [AdsSettings](../../api/abyss.ads.adssettings.md): Project Settings ▸ Ads.
- [IAdNetwork](../../api/abyss.ads.iadnetwork.md): what a network implements.

## See also

- [Test Ads](test-ads.md)
- [AdMob](admob.md)
- [In-app purchases](../purchases/purchases.md)
- [Using packages](../packages/using.md)
- [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)
