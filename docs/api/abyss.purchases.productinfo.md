# ProductInfo

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

A product as the store sells it now: its title, description and price in the player's own currency.

```csharp
public record ProductInfo
```

## Properties

### Product

```csharp
public required ProductKey Product { get; init; }
```

The product, as code names it.

### Id

```csharp
public required string Id { get; init; }
```

What the store knows it by.

### Kind

```csharp
public required ProductKind Kind { get; init; }
```

What buying it gives.

### Title

```csharp
public required string Title { get; init; }
```

Its title, in the player's language, as the store has it.

### Description

```csharp
public string Description { get; init; }
```

What it is, in the player's language, as the store has it; empty where it has nothing.

### Price

```csharp
public required string Price { get; init; }
```

What it costs, written as the store shows it to the player: `$0.99`. What to show in a shop.

### Amount

```csharp
public required decimal Amount { get; init; }
```

What it costs, as a number in [`ProductInfo.Currency`](abyss.purchases.productinfo.md#currency).

### Currency

```csharp
public required string Currency { get; init; }
```

The currency it costs in, by its three-letter code: `USD`.
