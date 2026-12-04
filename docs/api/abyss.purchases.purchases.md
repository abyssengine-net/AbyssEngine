# Purchases

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

The game's purchases, a world service: what the store sells and at what price, buying, granting what was bought, what the player owns, and restoring it. Got with `world.Services.Get<Purchases>()`, where the Purchases package is in the game.

```csharp
public sealed class Purchases
```

## Remarks

**Granting.** Every purchase is granted in one place, the handler given to [`OnBought`](abyss.purchases.purchases.md#onbought) as the game's plugin builds: one bought now, one left unfinished as the game last ran, one whose payment came through later, one bought outside the game. Once the handler returns, the purchase is finished with the store; where it throws, the purchase stays unfinished and comes to it again, at the latest when the game next starts. A purchase is never finished before it is granted, and never granted twice on one device.

**Asking.** Nothing waits for the store to be reached first: each call reaches it as it needs to and says how that went, a failure included, rather than throwing. The store is picked as the game starts: the Test Store in the editor, else the one a store's package added for where the game runs. Where none sells, every call fails as [`PurchaseError.NoStore`](abyss.purchases.purchaseerror.md).

**Owning** is asked of the store each time: a non-consumable or a subscription may be refunded, run out or bought on another device, so the game asks [`Purchases.Owns`](abyss.purchases.purchases.md#owns) as it starts rather than keeping it in a save. Where the store can't be asked, the answer is [`Ownership.Unknown`](abyss.purchases.ownership.md), never "not owned".

Its calls can be made from any code of the game's; the store is asked, and the handler and [`Purchases.OwnershipChanged`](abyss.purchases.purchases.md#ownershipchanged) run, on the engine thread between frames, as a flow's code does. What it is waiting on as the game stops is let go of.

## Properties

### Store

```csharp
public string? Store { get; }
```

The store purchases are made in, from the game's start - its plugins' BeforeFirstScene - on: `Test Store` in the editor; null where none sells.

### Account

```csharp
public Guid? Account { get; set; }
```

The player's account purchases are tied to from now on: an id of the game's own for the player, with nothing personal in it, which the store keeps with each purchase and gives back, so the game's server can tell whose a purchase is. Null for none.

## Methods

### AddStore

```csharp
public void AddStore(IPurchaseStore store)
```

Gives a store to sell in where it [`IPurchaseStore.RunsHere`](abyss.purchases.ipurchasestore.md#runshere): what a store's package does as its plugin builds, before the game starts.

**Parameters**

- `store`

**Exceptions**

- `InvalidOperationException`: The game has started, and its store was picked.

### OnBought

```csharp
public void OnBought(Action<Purchase> grant)
```

Grants every purchase with `grant`: adds what was bought to the player, and saves it. Once it returns, the purchase is finished with the store; where it throws, the purchase isn't finished, and comes to it again. Given once, as the game's plugin builds.

**Parameters**

- `grant`

**Exceptions**

- `InvalidOperationException`: A handler was given already: purchases are granted in one place.

### OnBought

```csharp
public void OnBought(Func<Purchase, Task> grant)
```

Grants every purchase with `grant`, which may wait, for the game's server to keep it: once its task finishes, the purchase is finished with the store; where it fails, the purchase isn't finished, and comes to it again. Given once, as the game's plugin builds.

**Parameters**

- `grant`

**Exceptions**

- `InvalidOperationException`: A handler was given already: purchases are granted in one place.

### Products

```csharp
public Task<ProductsResult> Products()
```

The products as the store sells them now - titles, descriptions and prices in the player's own language and currency - for a shop to show; asked each time, since prices change.

### Buy

```csharp
public Task<BuyResult> Buy(ProductKey product)
```

Buys `product`, as the store asks the player. Where it is bought, it is handed to the handler given to [`OnBought`](abyss.purchases.purchases.md#onbought) and granted before this returns.

**Parameters**

- `product`

**Returns** How it ended: bought, deferred until it is paid, cancelled by the player, or failed and why.

### Owns

```csharp
public Task<Ownership> Owns(ProductKey product)
```

Whether the player owns `product`: a non-consumable bought, or a subscription that runs. [`Ownership.Unknown`](abyss.purchases.ownership.md) where the store couldn't be asked.

**Parameters**

- `product`

### Owns

```csharp
public Task<Ownership> Owns(RewardKey reward)
```

Whether the player has `reward` through a product they own that gives it: no ads, through No Ads or a Starter Pack. [`Ownership.Unknown`](abyss.purchases.ownership.md) where the store couldn't be asked.

**Parameters**

- `reward`

### Owned

```csharp
public Task<OwnedResult> Owned()
```

What the player owns, as the store says now: non-consumables bought, and subscriptions that run.

### Restore

```csharp
public Task<OwnedResult> Restore()
```

Asks the store for what the player bought, on this device and others: what a Restore Purchases button does, which may ask the player to sign in, so only when they press it. Purchases it finds unfinished are granted.

**Returns** What the player owns after.

## Events

### OwnershipChanged

```csharp
public Action? OwnershipChanged
```

Raised on the engine thread as the store says what the player owns changed outside a purchase: a refund, a subscription run out or renewed. Ask [`Purchases.Owned`](abyss.purchases.purchases.md#owned) again.
