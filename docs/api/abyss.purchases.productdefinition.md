# ProductDefinition

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

A product the game sells, as Project Settings \> Purchases lists it.

```csharp
public sealed class ProductDefinition
```

## Properties

### Name

```csharp
public string Name { get; set; }
```

What code calls it: `Gems100`, for `Products.Gems100`.

### Id

```csharp
public string Id { get; set; }
```

What the stores know it by, the same in each: `gems_100`. Lowercase letters, digits, `_` and `.`, starting with a letter or a digit, which every store takes.

### Kind

```csharp
public ProductKind Kind { get; set; }
```

What buying it gives.

### Gives

```csharp
public List<RewardAmount> Gives { get; set; }
```

The rewards it gives, and how much of each: what [`Purchase.Gives`](abyss.purchases.purchase.md#gives) hands the game to grant.

### Test

```csharp
public TestListing Test { get; set; }
```

What the editor's Test Store sells it as; a real store says its own.
