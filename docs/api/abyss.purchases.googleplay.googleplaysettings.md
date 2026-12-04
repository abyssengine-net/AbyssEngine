# GooglePlaySettings

Class in `Abyss.Purchases.GooglePlay`, from `Abyss.Purchases.GooglePlay`.

What only Google Play needs to sell the products of Project Settings \> Purchases: Project Settings \> Purchases \> Google Play, kept in `settings/purchases-google-play.json`.

```csharp
public sealed class GooglePlaySettings
```

## Properties

### Subscriptions

```csharp
public List<GooglePlaySubscription> Subscriptions { get; set; }
```

The base plan, and the offer, each subscription is bought with; one not listed is bought with its first base plan's own price.
