# StorePurchase

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

A purchase as a store reports it: paid for, and not yet finished. A store may derive its own, to keep what it finishes the purchase with; the same object is handed back to [`Finish`](abyss.purchases.ipurchasestore.md#finish).

```csharp
public record StorePurchase
```

## Constructors

### StorePurchase

```csharp
public StorePurchase(StoreProduct Product, string TransactionId, DateTimeOffset Time)
```

A purchase as a store reports it: paid for, and not yet finished. A store may derive its own, to keep what it finishes the purchase with; the same object is handed back to [`Finish`](abyss.purchases.ipurchasestore.md#finish).

**Parameters**

- `Product`: What was bought, as the store was handed it.
- `TransactionId`: The store's own id of this purchase, never the same for two.
- `Time`: When it was paid for.

## Properties

### Product

```csharp
public StoreProduct Product { get; init; }
```

What was bought, as the store was handed it.

### TransactionId

```csharp
public string TransactionId { get; init; }
```

The store's own id of this purchase, never the same for two.

### Time

```csharp
public DateTimeOffset Time { get; init; }
```

When it was paid for.

### Receipt

```csharp
public string Receipt { get; init; }
```

The store's signed proof of it, for a game's server; empty where it has none.

### Account

```csharp
public Guid? Account { get; init; }
```

The player's account it was bought for; null where none was said.
