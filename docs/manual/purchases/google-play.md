# Google Play

The **Purchases: Google Play** package sells your products in a game built for Android, through Google Play Billing. Your game's code is the same as in the editor, where the [Test Store](test-store.md) sells.

## Set it up

1. Add **Purchases: Google Play** in the Package Manager. It adds Purchases too.
2. In Play Console, create the app with the same **Package Name** as **Player ▸ Android**.
3. Upload a build signed with your release key to a testing track, such as internal testing. Google Play sells only to an app it has.
4. Under **Monetize**, create each product with the **Id** it has in **Project Settings ▸ Purchases**: one-time products for consumables and non-consumables, subscriptions for subscriptions.
5. Add your Google account under **License testing**, and install the game from the testing track's link. Test purchases aren't charged.

## Subscriptions

A subscription is bought with its first base plan, at that base plan's own price. To sell another base plan or an offer, list the subscription in **Project Settings ▸ Purchases ▸ Google Play**:

| Property | Description |
| --- | --- |
| **Product** | The subscription. |
| **Base Plan** | The base plan's id in Play Console, such as `monthly`. |
| **Offer** | An offer's id of that base plan, or empty for the base plan's own price. |

## How Google Play sells

- **Pending purchases.** A purchase paid later, such as with cash at a shop, ends as `Deferred`. Your `OnBought` handler gets it once it's paid, even if the game was closed.
- **Finishing.** A consumable is consumed and anything else is acknowledged once your handler has granted it. Google Play refunds a purchase not acknowledged within three days.
- **Restore.** Google Play keeps purchases on all of the player's devices, so `Restore` asks for the same as `Owned`.
- **Receipts.** A purchase's `Receipt` is its purchase token. Your server can check it with the Google Play Developer API before granting.

## See also

- [In-app purchases](purchases.md)
- [Stores](stores.md)
- [Build for Android](../getting-started/build.md#build-for-android)
