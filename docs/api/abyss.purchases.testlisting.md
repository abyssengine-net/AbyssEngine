# TestListing

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

What the editor's Test Store sells a product as: its title and its price.

```csharp
public sealed class TestListing
```

## Properties

### Title

```csharp
public string Title { get; set; }
```

Its title, as the store shows it; its name where this is empty.

### Price

```csharp
public double Price { get; set; }
```

What it costs, in [`TestListing.Currency`](abyss.purchases.testlisting.md#currency).

### Currency

```csharp
public string Currency { get; set; }
```

The currency, by its three-letter code: `USD`, `EUR`.
