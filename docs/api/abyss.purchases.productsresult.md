# ProductsResult

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

What [`Purchases.Products`](abyss.purchases.purchases.md#products) found the store sells now.

```csharp
public record ProductsResult
```

## Constructors

### ProductsResult

```csharp
public ProductsResult(IReadOnlyList<ProductInfo> Products, PurchaseFailure? Failure = null)
```

What [`Purchases.Products`](abyss.purchases.purchases.md#products) found the store sells now.

**Parameters**

- `Products`: The products the store sells, in the order Project Settings \> Purchases lists them; those it doesn't sell are left out.
- `Failure`: Why the store couldn't be asked; null where it was.

## Properties

### Products

```csharp
public IReadOnlyList<ProductInfo> Products { get; init; }
```

The products the store sells, in the order Project Settings \> Purchases lists them; those it doesn't sell are left out.

### Failure

```csharp
public PurchaseFailure? Failure { get; init; }
```

Why the store couldn't be asked; null where it was.

## Methods

### Of

```csharp
public ProductInfo? Of(ProductKey product)
```

The store's listing of `product`, or null where it doesn't sell it or couldn't be asked.

**Parameters**

- `product`
