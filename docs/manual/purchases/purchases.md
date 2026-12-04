# In-app purchases

The Purchases package sells what a game offers inside it: gems, a level pack, a season pass. Your code buys a product, grants it in one place and asks what the player owns. The code is the same for every store.

## The Purchases package

Purchases is the package `abyss.purchases`. Install it from **Window ▸ Package Manager** (see [Using packages](../packages/using.md)).

In the editor, the game buys in the [Test Store](test-store.md). A built game buys in its platform's store, through that store's own package (see [Stores](stores.md)).

## Products

**Edit ▸ Project Settings ▸ Purchases** lists the products the game sells.

| Property | Description |
| --- | --- |
| **Name** | What your code calls it. **Gems100** is `Products.Gems100`. |
| **Id** | What the stores know it by, such as `gems_100`. Set the product up with this id in each store. Lowercase letters, digits, `_` and `.`. |
| **Kind** | **Consumable**, **Non Consumable** or **Subscription**. |
| **Gives** | The rewards it gives, and how much of each. |
| **Test** | The title and price the [Test Store](test-store.md) sells it for. |

| Kind | For | After a purchase |
| --- | --- | --- |
| Consumable | Coins, gems, an extra life | Granted once. It can be bought again. |
| Non Consumable | A level pack, no ads | Owned for good, on all the player's devices. |
| Subscription | A season pass, a membership | Owned while the player pays for it. |

The list gives your code a key for each product, such as `Products.Gems100`, so a typo fails the build.

## Rewards

**Rewards** lists what products give: gems, coins, no ads. Each is a key in your code, such as `Rewards.Gems`. A product's **Gives** picks rewards from that list, with an amount for each: a Starter Pack can give 300 gems and no ads. For something the player either has or not, such as no ads, leave the amount at 1.

The game decides what a reward means. A purchase hands its rewards to your handler, which grants them.

## Granting purchases

Grant every purchase in one handler. Give it to `OnBought` when your plugin builds:

```csharp
public sealed class ShopPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        Purchases purchases = world.Services.Get<Purchases>();
        purchases.OnBought(purchase =>
        {
            Wallet wallet = world.Preferences.Load<Wallet>();
            wallet.Gems += purchase.AmountOf(Rewards.Gems);
            wallet.Coins += purchase.AmountOf(Rewards.Coins);
            world.Preferences.Save(wallet);
        });
    }
}

[Preferences("wallet")]
public sealed partial class Wallet
{
    public int Gems;
    public int Coins;
}
```

Grant all of a purchase's rewards and save once, so a purchase is granted completely or not at all. `purchase.Gives` lists them all, and `purchase.Product` says which product it was.

The handler gets every purchase:

- one the player buys now, before `Buy` returns;
- one left unfinished when the game last stopped, such as a crash just after the player paid;
- one paid for later, after `Buy` said it was deferred;
- one bought outside the game, such as on the store's page.

When the handler returns, the store is told the purchase is finished. If the handler throws, the purchase stays unfinished and comes back to it, at the latest when the game next starts. A purchase is never finished before it's granted, and never granted twice on the same device. Stores refund a purchase that stays unfinished too long: Google Play does after three days.

The handler can be `async`, for a game that keeps purchases on its own server:

```csharp
purchases.OnBought(async purchase =>
{
    // Throws when the server can't be reached: the purchase then comes again.
    await server.Grant(purchase.TransactionId, purchase.Receipt);
});
```

`TransactionId` is different for every purchase, so your server can tell a repeat. `Receipt` is the store's signed proof, which your server checks with the store before it grants.

## Buying

```csharp
BuyResult result = await purchases.Buy(Products.Gems100);
```

| Outcome | Meaning |
| --- | --- |
| `Bought` | Paid for, and granted by your handler before `Buy` returned. `Granted` is false if the handler threw. |
| `Deferred` | Waiting for payment or for someone's approval, such as a parent's. Show that it's pending. Once it's paid, it comes to your handler. |
| `Cancelled` | The player changed their mind. |
| `Failed` | `Failure` says why. |

`Buy` doesn't throw when the store fails. `Failure.Error` says what kind of failure it was, `Failure.CanRetry` whether trying again later can work, and `Failure.Message` what happened, for the log.

| Error | Cause |
| --- | --- |
| `NoStore` | No store's package in the game is for this platform. |
| `NotConnected` | The store can't be reached now, such as with no network. |
| `NotAllowed` | Purchases are turned off, by parental controls or with no account signed in. |
| `UnknownProduct` | The store doesn't sell the product. Check its id in the store. |
| `AlreadyOwned` | The player owns it already, or a consumable's last purchase isn't granted yet. |
| `Busy` | It's being bought already, or waits for payment. |
| `PaymentDeclined` | The store didn't take the payment. |
| `Cancelled` | The player cancelled a sign-in the store asked for. |
| `Unverified` | The store's proof of the purchase didn't check out. |
| `Other` | Something else. |

Call `Buy`, and the calls below, from a flow, a plugin hook or your UI's code (see [A game's start, flows and services](../scripting/lifecycle.md)). The store is asked, and your handler runs, on the engine thread between frames.

Your plugin's `BeforeFirstScene` can ask too, for example whether the player owns No Ads before the first scene decides on a banner. The first scene then waits for the store's answer.

## Prices

Show the store's price, never one written into the game: it's in the player's currency, and the store can change it. Ask each time the shop opens:

```csharp
ProductsResult listed = await purchases.Products();
string price = listed.Of(Products.Gems100)?.Price ?? "";   // "$0.99", in the player's currency
```

A `ProductInfo` also has the `Title` and `Description` the store shows, the `Amount` as a number and the `Currency` code.

## What the player owns

Non-consumables and subscriptions stay with the player's store account. Ask the store when the game starts instead of keeping them in a save file: a purchase can be refunded, a subscription can run out, and the player can buy on another device.

```csharp
Ownership noAds = await purchases.Owns(Products.NoAds);
```

To ask for a reward instead, pass its key. The player has it when they own any non-consumable or subscription that gives it, so ads stay off after No Ads or a Starter Pack that includes it:

```csharp
Ownership adsOff = await purchases.Owns(Rewards.NoAds);
```

A consumable's rewards are never owned: your handler adds them to the player's save.

| Ownership | Meaning |
| --- | --- |
| `Owned` | A non-consumable bought, or a subscription that runs. |
| `NotOwned` | Never bought, refunded or run out. A consumable is never owned. |
| `Unknown` | The store couldn't be asked, such as offline. Keep what the game last knew, and ask again later. |

`Owned()` lists everything the player owns, with when a subscription runs out. The `OwnershipChanged` event is raised when the store reports a change outside a purchase, such as a refund.

## Restoring purchases

Give the player a **Restore Purchases** button: the App Store requires one. It calls:

```csharp
OwnedResult restored = await purchases.Restore();
```

Restore can ask the player to sign in to the store, so call it only when the player presses the button.

## The player's account

If your game has its own accounts, set `Account` to an id of the player's, with nothing personal in it. The store keeps it with each purchase, and `purchase.Account` gives it back, so your server knows whose purchase it is:

```csharp
purchases.Account = player.Id;   // a Guid of your own
```

## In the Scripting API

- [Purchases](../../api/abyss.purchases.purchases.md): buying, granting, owning and restoring.
- [Purchase](../../api/abyss.purchases.purchase.md), [BuyResult](../../api/abyss.purchases.buyresult.md) and [PurchaseFailure](../../api/abyss.purchases.purchasefailure.md): what a purchase is and how it ended.
- [PurchasesSettings](../../api/abyss.purchases.purchasessettings.md): the products and the rewards.

## See also

- [The Test Store](test-store.md)
- [Stores](stores.md)
- [Project settings declared in code](../concepts/csharp.md#project-settings-declared-in-code)
