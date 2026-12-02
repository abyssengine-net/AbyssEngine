# OwnedProduct

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

A product the player owns: a non-consumable bought, or a subscription that runs.

```csharp
public record OwnedProduct
```

## Properties

### Product

```csharp
public required ProductKey Product { get; init; }
```

The product, as code names it.

### ProductId

```csharp
public required string ProductId { get; init; }
```

What the store knows it by.

### Kind

```csharp
public required ProductKind Kind { get; init; }
```

What buying it gave.

### Gives

```csharp
public IReadOnlyList<RewardAmount> Gives { get; init; }
```

The rewards it gives, as Project Settings \> Purchases says: those the player has while they own it.

### TransactionId

```csharp
public required string TransactionId { get; init; }
```

The store's id of the purchase that gave it.

### Bought

```csharp
public required DateTimeOffset Bought { get; init; }
```

When it was bought.

### Expires

```csharp
public DateTimeOffset? Expires { get; init; }
```

When a subscription runs out unless it is renewed; null for a non-consumable, or where the store doesn't say.

### Renews

```csharp
public bool Renews { get; init; }
```

Whether a subscription is renewed as it runs out; false for a non-consumable.

### Receipt

```csharp
public string Receipt { get; init; }
```

The store's signed proof of it, for the game's server; empty where the store gives none.
