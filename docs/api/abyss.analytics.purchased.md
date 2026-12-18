# Purchased

Record struct in `Abyss.Analytics`, from `Abyss.Analytics`.

The player bought something with real money: sent as `purchased`, what a service counts the game's revenue by.

```csharp
public readonly record struct Purchased
```

## Constructors

### Purchased

```csharp
public Purchased(string Product, string Category, decimal Price, string Currency)
```

The player bought something with real money: sent as `purchased`, what a service counts the game's revenue by.

**Parameters**

- `Product`: What was bought, by its store id: `gems_100`.
- `Category`: What kind of product it is: `Gems`, `LevelPacks`.
- `Price`: What it cost, in `Currency`: `0.99`.
- `Currency`: The currency it cost in, by its three-letter code: `USD`.

## Properties

### Product

```csharp
public string Product { get; init; }
```

What was bought, by its store id: `gems_100`.

### Category

```csharp
public string Category { get; init; }
```

What kind of product it is: `Gems`, `LevelPacks`.

### Price

```csharp
public decimal Price { get; init; }
```

What it cost, in `Currency`: `0.99`.

### Currency

```csharp
public string Currency { get; init; }
```

The currency it cost in, by its three-letter code: `USD`.
