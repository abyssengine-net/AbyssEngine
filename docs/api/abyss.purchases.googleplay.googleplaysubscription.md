# GooglePlaySubscription

Class in `Abyss.Purchases.GooglePlay`, from `Abyss.Purchases.GooglePlay`.

How a subscription is bought in Google Play: its base plan, and an offer of it or none.

```csharp
public sealed class GooglePlaySubscription
```

## Properties

### Product

```csharp
public ProductKey Product { get; set; }
```

The subscription.

### BasePlan

```csharp
public string BasePlan { get; set; }
```

The base plan's id, as Play Console has it: `monthly`.

### Offer

```csharp
public string Offer { get; set; }
```

An offer's id of the base plan, as Play Console has it; empty for the base plan's own price.
