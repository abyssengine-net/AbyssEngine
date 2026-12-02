# StoreBuy

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

How a store's [`Buy`](abyss.purchases.ipurchasestore.md#buy) ended.

```csharp
public record StoreBuy
```

## Constructors

### StoreBuy

```csharp
public StoreBuy(BuyOutcome Outcome, StorePurchase? Purchase = null, PurchaseFailure? Failure = null)
```

How a store's [`Buy`](abyss.purchases.ipurchasestore.md#buy) ended.

**Parameters**

- `Outcome`: How it ended.
- `Purchase`: The purchase, where it was bought: paid for and not yet finished.
- `Failure`: Why it couldn't be bought, where it failed.

## Properties

### Outcome

```csharp
public BuyOutcome Outcome { get; init; }
```

How it ended.

### Purchase

```csharp
public StorePurchase? Purchase { get; init; }
```

The purchase, where it was bought: paid for and not yet finished.

### Failure

```csharp
public PurchaseFailure? Failure { get; init; }
```

Why it couldn't be bought, where it failed.
