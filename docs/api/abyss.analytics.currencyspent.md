# CurrencySpent

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player spent some of a game's currency: sent as `currency_spent`.

```csharp
public readonly record struct CurrencySpent
```

## Constructors

### CurrencySpent

```csharp
public CurrencySpent(string Currency, double Amount, string Category, string Item)
```

The player spent some of a game's currency: sent as `currency_spent`.

**Parameters**

- `Currency`: The currency: `Gems`. Letters only, as some services take no other.
- `Amount`: How much was spent.
- `Category`: What kind of thing it was spent on: `Weapons`, `Boosts`.
- `Item`: What it was spent on: `Sword`.

## Properties

### Currency

```csharp
public string Currency { get; init; }
```

The currency: `Gems`. Letters only, as some services take no other.

### Amount

```csharp
public double Amount { get; init; }
```

How much was spent.

### Category

```csharp
public string Category { get; init; }
```

What kind of thing it was spent on: `Weapons`, `Boosts`.

### Item

```csharp
public string Item { get; init; }
```

What it was spent on: `Sword`.
