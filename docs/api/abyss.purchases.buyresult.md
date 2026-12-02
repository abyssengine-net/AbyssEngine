# BuyResult

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

How a [`Purchases.Buy`](abyss.purchases.purchases.md#buy) ended.

```csharp
public record BuyResult
```

## Constructors

### BuyResult

```csharp
public BuyResult(BuyOutcome Outcome, Purchase? Purchase = null, PurchaseFailure? Failure = null)
```

How a [`Purchases.Buy`](abyss.purchases.purchases.md#buy) ended.

**Parameters**

- `Outcome`: How it ended.
- `Purchase`: The purchase, where it was bought; null otherwise.
- `Failure`: Why it couldn't be bought, where it failed; null otherwise.

## Properties

### Outcome

```csharp
public BuyOutcome Outcome { get; init; }
```

How it ended.

### Purchase

```csharp
public Purchase? Purchase { get; init; }
```

The purchase, where it was bought; null otherwise.

### Failure

```csharp
public PurchaseFailure? Failure { get; init; }
```

Why it couldn't be bought, where it failed; null otherwise.

### Granted

```csharp
public bool Granted { get; init; }
```

Whether a purchase bought was granted before `Buy` returned. False where the game's handler threw, or none was given yet: then the purchase waits, unfinished, and comes to the handler again, at the latest when the game next starts.
