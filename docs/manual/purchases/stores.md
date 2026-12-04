# Stores

A store sells a game's products on its platform, through a package of its own that needs Purchases. Your game's code is the same for every store.

## Which store sells

| Where the game runs | Store |
| --- | --- |
| Play in the editor | The [Test Store](test-store.md). |
| A built game | The store whose package is in the game and sells on that platform. |
| A built game with no store for its platform | None: every call fails with `NoStore`, and ownership is `Unknown`. |

**Project Settings ▸ Purchases** holds nothing of one store. What a store needs of its own, such as a different id for a product, goes on that store's settings page.

## Making a store's package

A store's package lists `abyss.purchases` in its `dependencies` (see [Making a package](../packages/making.md)), and gives Purchases its store when its plugin builds. Its plugin builds after Purchases' and before the game's:

```csharp
[assembly: AbyssPlugin<WebShopPlugin>]

public sealed class WebShopPlugin : IPlugin
{
    public void Build(Schedule schedule) =>
        schedule.World.Services.Get<Purchases>().AddStore(new WebShop());
}
```

The store implements `IPurchaseStore`:

| Member | What it does |
| --- | --- |
| `Name` | What the store is called. Each purchase says it was bought there. |
| `RunsHere` | Whether it sells where the game runs now. A built game uses the first store that does. |
| `Connect` | Reaches the store. It then tells `events.Arrived` of every purchase that's paid for and not finished, and of each one that arrives later. |
| `Products` | The products with the store's titles and prices. |
| `Buy` | Buys a product, and gives back the purchase unfinished. |
| `Finish` | Finishes a purchase the game granted: a consumable is used up, anything else is kept. |
| `Owned` | What the player owns. |
| `Restore` | Asks the store for the player's purchases, then says what they own. |

A store reports failures as a `PurchaseFailure` instead of throwing. After a call fails with `NotConnected`, `Connect` is called again before the next call. Purchases calls the store on the engine thread, and `IStoreEvents` can be called from any thread. A store can tell of the same purchase as often as it likes: Purchases grants it once.

## In the Scripting API

- [IPurchaseStore](../../api/abyss.purchases.ipurchasestore.md): what a store implements.
- [IStoreEvents](../../api/abyss.purchases.istoreevents.md): what it tells the game between calls.
- [StorePurchase](../../api/abyss.purchases.storepurchase.md): a purchase as a store reports it.

## See also

- [In-app purchases](purchases.md)
- [The Test Store](test-store.md)
- [App Store](app-store.md)
- [Google Play](google-play.md)
