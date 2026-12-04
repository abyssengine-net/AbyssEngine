# Purchases: App Store

The App Store's store for Purchases. A game built for iOS sells the products of Project Settings >
Purchases through StoreKit 2, with no code of its own: the same `Buy`, `Products`, `Owned` and
`Restore` calls the editor's Test Store answers.

Each product is sold by its id in Project Settings > Purchases, set up the same in App Store Connect.
A purchase's receipt is its transaction's signed JWS, which a game's server can check with the App
Store Server API.

© Null Software LLC, 2026. MIT OR Apache-2.0.
