# Purchases

In-app purchases for AbyssEngine games: consumables, non-consumables and subscriptions, bought and
granted the same way whichever store sells them.

The products are listed in Project Settings > Purchases, and the game's code names each by a key,
such as `Products.Gems100`. Every purchase is granted in one handler, and finished with the store
only once it has been granted; one the game couldn't grant comes to the handler again, and none is
granted twice on one device.

In the editor the game buys in the Test Store, which asks in its window how each purchase ends and
keeps what was bought in the project's cache. A built game buys in its platform's store, through
that store's own package. A store's package implements `IPurchaseStore` and gives it to
`Purchases.AddStore` as its plugin builds.

© Null Software LLC, 2026. MIT OR Apache-2.0.
