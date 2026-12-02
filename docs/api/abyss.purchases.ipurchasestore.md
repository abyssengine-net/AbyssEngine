# IPurchaseStore

Interface in `Abyss.Purchases`, from `Abyss.Purchases`.

A store that sells a game's products: what a store's package gives [`Purchases.AddStore`](abyss.purchases.purchases.md#addstore) as its plugin builds. The game never calls it; [`Purchases`](abyss.purchases.purchases.md) does, on the engine thread.

```csharp
public interface IPurchaseStore
```

## Remarks

A store reports what went wrong as a [`PurchaseFailure`](abyss.purchases.purchasefailure.md) rather than throwing; one that throws is taken as [`PurchaseError.Other`](abyss.purchases.purchaseerror.md). A call that fails with [`PurchaseError.NotConnected`](abyss.purchases.purchaseerror.md) has [`Connect`](abyss.purchases.ipurchasestore.md#connect) called again before the next.

`stopping` is canceled as the game stops; what is waiting on the store then is let go of.

## Properties

### Name

```csharp
string Name { get; }
```

What the store is called, as purchases say they were bought in it: `Test Store`.

### RunsHere

```csharp
bool RunsHere { get; }
```

Whether it sells where the game runs now: a phone store on its own phones only.

## Methods

### Connect

```csharp
Task<PurchaseFailure?> Connect(IReadOnlyList<StoreProduct> products, IStoreEvents events, CancellationToken stopping)
```

Reaches the store, to sell `products`: called before anything else, and again after a call failed as [`PurchaseError.NotConnected`](abyss.purchases.purchaseerror.md). Once it is reached, every purchase paid for and not finished is told to `events`, which is told of each that arrives later, until `stopping`.

**Parameters**

- `products`
- `events`
- `stopping`

**Returns** Null where it was reached; why not, where it wasn't.

### Products

```csharp
Task<ProductsResult> Products(CancellationToken stopping)
```

The products as the store sells them now, with their prices in the player's currency.

**Parameters**

- `stopping`

### Buy

```csharp
Task<StoreBuy> Buy(StoreProduct product, Guid? account, CancellationToken stopping)
```

Buys `product`, asking the player as the store does. A purchase bought is handed back unfinished, and finished once the game granted it.

**Parameters**

- `product`: What to buy.
- `account`: The player's account to tie it to, with nothing personal in it; null for none.
- `stopping`: Canceled as the game stops.

### Finish

```csharp
Task<PurchaseFailure?> Finish(StorePurchase purchase, CancellationToken stopping)
```

Finishes a purchase the game granted: a consumable used up, so it can be bought again; anything else kept as the player's. Until then the store tells of it again.

**Parameters**

- `purchase`
- `stopping`

**Returns** Null where it was finished; why not, where it wasn't.

### Owned

```csharp
Task<OwnedResult> Owned(CancellationToken stopping)
```

What the player owns, as the store says now.

**Parameters**

- `stopping`

### Restore

```csharp
Task<OwnedResult> Restore(CancellationToken stopping)
```

What the player owns, after asking the store to send what they bought on other devices and before: what a Restore Purchases button does, which may ask the player to sign in. Unfinished purchases it finds are told to the events.

**Parameters**

- `stopping`
