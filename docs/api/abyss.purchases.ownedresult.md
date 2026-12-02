# OwnedResult

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

What the player owns, as [`Purchases.Owned`](abyss.purchases.purchases.md#owned) or [`Purchases.Restore`](abyss.purchases.purchases.md#restore) found.

```csharp
public record OwnedResult
```

## Constructors

### OwnedResult

```csharp
public OwnedResult(IReadOnlyList<OwnedProduct> Products, PurchaseFailure? Failure = null)
```

What the player owns, as [`Purchases.Owned`](abyss.purchases.purchases.md#owned) or [`Purchases.Restore`](abyss.purchases.purchases.md#restore) found.

**Parameters**

- `Products`: What they own: non-consumables and subscriptions that run.
- `Failure`: Why the store couldn't be asked; null where it was. Where it couldn't, nothing is known to be owned or not.

## Properties

### Products

```csharp
public IReadOnlyList<OwnedProduct> Products { get; init; }
```

What they own: non-consumables and subscriptions that run.

### Failure

```csharp
public PurchaseFailure? Failure { get; init; }
```

Why the store couldn't be asked; null where it was. Where it couldn't, nothing is known to be owned or not.

### Known

```csharp
public bool Known { get; }
```

Whether the store was asked: false where it couldn't be, and nothing is known.

## Methods

### Of

```csharp
public Ownership Of(ProductKey product)
```

Whether `product` is owned: unknown where the store couldn't be asked.

**Parameters**

- `product`

### Of

```csharp
public Ownership Of(RewardKey reward)
```

Whether the player has `reward` through a product they own that gives it - no ads, through No Ads or a Starter Pack - unknown where the store couldn't be asked. A consumable's rewards are the game's to keep, and never counted here.

**Parameters**

- `reward`
