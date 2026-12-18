# CurrencyEarned

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player earned some of a game's currency: sent as `currency_earned`.

```csharp
public readonly record struct CurrencyEarned
```

## Constructors

### CurrencyEarned

```csharp
public CurrencyEarned(string Currency, double Amount, string Category, string Item)
```

The player earned some of a game's currency: sent as `currency_earned`.

**Parameters**

- `Currency`: The currency: `Gems`. Letters only, as some services take no other.
- `Amount`: How much was earned.
- `Category`: What kind of thing gave it: `Reward`, `Purchase`.
- `Item`: What gave it: `DailyBonus`, `gems_100`.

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

How much was earned.

### Category

```csharp
public string Category { get; init; }
```

What kind of thing gave it: `Reward`, `Purchase`.

### Item

```csharp
public string Item { get; init; }
```

What gave it: `DailyBonus`, `gems_100`.
