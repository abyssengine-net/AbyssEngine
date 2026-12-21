# Ads

Ads for AbyssEngine games: banners, interstitials and rewarded ads, shown the same way whichever ad
network serves them.

The places the game shows ads are listed in Project Settings > Ads, and the game's code names each by
a key, such as `AdSlots.ExtraLife`. Each full-screen slot has an ad loaded ahead, so `Show` shows one
at once, and `IsReady` says whether one is there. The player's consent is asked as the game starts,
where the law needs it, and nothing is loaded before. The game's sound is muted while a full-screen
ad shows.

In the editor the game shows Test Ads: stand-ins drawn over the Game view, answered there or in
Window > Ads > Test Ads. A built game shows a network's ads, through that network's own package. A
network's package implements `IAdNetwork` and gives it to `Ads.AddNetwork` as its plugin builds.

© Null Software LLC, 2026. MIT OR Apache-2.0.
