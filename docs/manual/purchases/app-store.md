# App Store

The **Purchases: App Store** package sells your products in a game built for iOS, through StoreKit 2. Your game's code is the same as in the editor, where the [Test Store](test-store.md) sells.

## Set it up

1. Add **Purchases: App Store** in the Package Manager. It adds Purchases too.
2. In App Store Connect, create the app with the same **Bundle Identifier** as **Player ▸ iOS**.
3. Under **Monetization**, create each product with the **Id** it has in **Project Settings ▸ Purchases**: consumables and non-consumables under **In-App Purchases**, subscriptions in a subscription group under **Subscriptions**. Fill in each product's availability, price, localization and review screenshot, and the subscription group's localization, until each says **Ready to Submit**.
4. Accept the **Paid Apps** agreement under **Business**. The App Store sells nothing, in the sandbox either, until it's active.
5. Create a **Sandbox Apple Account** under **Users and Access ▸ Sandbox**. On the iPhone, sign in to it under **Settings ▸ Developer ▸ Sandbox Apple Account**, not with your own Apple Account.
6. Build the game for an iPhone and run it. Sandbox purchases aren't charged.

A StoreKit configuration file, Xcode's local test store, works only when Xcode runs the app. The game's build doesn't, so test with the sandbox.

### In the sandbox

- **New products.** A product can take a while to reach the sandbox after it's created, a subscription longer than the rest. Until then `Products` leaves it out, and `Buy` fails with `UnknownProduct`.
- **Renewals.** A subscription renews every few minutes: a month is five. Each renewal changes what `Owned` says while the game runs.
- **Purchase sheets.** A sheet nobody answers closes after about two minutes, and the purchase ends as `Cancelled`.

## How the App Store sells

- **Ask to Buy.** A purchase that waits for a parent's approval ends as `Deferred`. Your `OnBought` handler gets it once it's approved, even if the game was closed.
- **Finishing.** A purchase is finished once your handler has granted it. An unfinished one comes back each time the game starts. While a consumable's purchase is unfinished, buying it again gives back that same purchase, and the player isn't charged twice.
- **Subscriptions.** Each renewal is the App Store's own transaction. The package finishes it, and it changes what `Owned` says rather than coming to `OnBought`. `Owned` gives a subscription's `Expires` and whether it `Renews`.
- **Family Sharing.** A product a family member bought and shares with the player is owned, as the App Store shows it as purchased.
- **Restore.** `Restore` asks the App Store for the player's purchases, which may ask them to sign in, then gives what they own. App Review asks for a **Restore Purchases** button in a game that sells non-consumables or subscriptions.
- **Receipts.** A purchase's `Receipt` is its transaction's signed JWS. Your server can check it with the App Store Server API before granting.
- **Accounts.** `Purchases.Account` is the transaction's app account token, which your server sees in the JWS.

Offers that need your server's signature, promotional and win-back offers, aren't sold yet. An introductory offer is: the App Store applies it on its own to a player who can have it.

## See also

- [In-app purchases](purchases.md)
- [Stores](stores.md)
- [Build for iOS](../getting-started/build.md#build-for-ios)
