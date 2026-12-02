# StoreProduct

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

A product of Project Settings \> Purchases as a store is handed it: what code calls it, its id and its kind.

```csharp
public record StoreProduct
```

## Constructors

### StoreProduct

```csharp
public StoreProduct(ProductKey Key, string Id, ProductKind Kind)
```

A product of Project Settings \> Purchases as a store is handed it: what code calls it, its id and its kind.

**Parameters**

- `Key`: What code calls it.
- `Id`: What the store knows it by.
- `Kind`: What buying it gives, which decides how the store finishes a purchase of it.

## Properties

### Key

```csharp
public ProductKey Key { get; init; }
```

What code calls it.

### Id

```csharp
public string Id { get; init; }
```

What the store knows it by.

### Kind

```csharp
public ProductKind Kind { get; init; }
```

What buying it gives, which decides how the store finishes a purchase of it.
