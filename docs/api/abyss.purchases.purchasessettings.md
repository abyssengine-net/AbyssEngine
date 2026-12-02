# PurchasesSettings

Class in `Abyss.Purchases`, from `Abyss.Purchases`.

The products the game sells, Project Settings \> Purchases: each named for code, known to the stores by one id, and of a kind. Kept in `settings/purchases.json`, which a built game carries.

```csharp
public sealed class PurchasesSettings
```

## Remarks

Nothing here belongs to one store. A store's own package keeps what only it needs on a page of its own; each store sells a product by its [`ProductDefinition.Id`](abyss.purchases.productdefinition.md#id), which is set up the same in every store's console.

## Properties

### Products

```csharp
public List<ProductDefinition> Products { get; set; }
```

The products, each a key of `Products` in the game's code.

### Rewards

```csharp
public List<RewardDefinition> Rewards { get; set; }
```

What the products give the player, each a key of `Rewards` in the game's code.

## Methods

### Of

```csharp
public ProductDefinition? Of(ProductKey product)
```

The product named `product`, or null where none is.

**Parameters**

- `product`
