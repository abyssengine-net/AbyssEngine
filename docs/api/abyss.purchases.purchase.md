# Purchase

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

A purchase the store says is paid for, as [`OnBought`](abyss.purchases.purchases.md#onbought) is handed it to grant.

```csharp
public record Purchase
```

## Properties

### Product

```csharp
public required ProductKey Product { get; init; }
```

What was bought, as code names it: compare it with `Products.Gems100`.

### ProductId

```csharp
public required string ProductId { get; init; }
```

What the store knows it by: its id in Project Settings \> Purchases.

### Kind

```csharp
public required ProductKind Kind { get; init; }
```

What buying it gives.

### Gives

```csharp
public IReadOnlyList<RewardAmount> Gives { get; init; }
```

The rewards it gives, and how much of each, as Project Settings \> Purchases says as it is granted: grant them all, and save once, so the purchase is granted whole or not at all.

### TransactionId

```csharp
public required string TransactionId { get; init; }
```

The store's own id of this purchase, never the same for two: what a game that keeps purchases on its own server tells a repeat by.

### Time

```csharp
public required DateTimeOffset Time { get; init; }
```

When it was paid for.

### Store

```csharp
public required string Store { get; init; }
```

The store it was bought in: `Test Store`.

### Receipt

```csharp
public string Receipt { get; init; }
```

The store's signed proof of it, as the store gives it, for the game's server to check with the store before it grants; empty where the store gives none.

### Account

```csharp
public Guid? Account { get; init; }
```

The player's account it was bought for, as [`Purchases.Account`](abyss.purchases.purchases.md#account) said; null where none was.

## Methods

### AmountOf

```csharp
public int AmountOf(RewardKey reward)
```

How much of `reward` it gives: 0 where it gives none.

**Parameters**

- `reward`
