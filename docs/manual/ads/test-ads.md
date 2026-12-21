# Test Ads

When you play in the editor, the game's ads come from Test Ads. It draws a stand-in for each ad over the **Game** view, as a phone draws a network's ads over a game, and lets you try what real networks do that your game has to handle.

## Banners

A banner shows as a gray strip at its slot's edge, inside the safe area, about as tall as a real one for the Game view's width. It says which slot it is, and **for children** where **Made For Children** is ticked. The safe area grows by it, and `BannerArea` tells your game what it covers, as on a phone.

## Full-screen ads

A full-screen ad covers the whole **Game** view, and the game gets no keyboard, mouse or gamepad until it closes. Answer it with its buttons, or in **Window ▸ Ads ▸ Test Ads**, which opens:

| Button | What the game gets |
| --- | --- |
| **Watched** | `Rewarded` for a rewarded slot, `Shown` for an interstitial. |
| **Closed Early** | `Shown`, with no reward. |
| **Failed** | `Failed`, with `ShowFailed`. |

Tick **Show Without Asking** to watch every ad at once, without the question.

## No Fill

Tick **No Fill** to try a network with no ad to give. Every load and banner fails with `NoFill`, so `IsReady` stays false and `Show` returns `NotReady`, and the log says so.

## Consent

Tick **Consent Required** to play as a player where the law needs consent. The game then shows the Test Consent Form over the **Game** view, as it starts or when it calls `AskConsent`, and nothing loads until it's answered with **Consent** or **Do Not Consent**. `PrivacyOptionsNeeded` is true once it's answered, and `ShowPrivacyOptions` shows the form again.

Test Ads keeps the answer, and what it's set to, in the project's `cache/test-ads.json`, so they last after Stop and after the editor closes. **Forget Consent** forgets the answer, as a new install would.

## Loaded

While the game plays, **Loaded** lists the slots with an ad loaded, and the banner shown.

## See also

- [Ads](ads.md)
