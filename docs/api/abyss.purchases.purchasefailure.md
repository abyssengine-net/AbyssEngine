# PurchaseFailure

Record in `Abyss.Purchases`, from `Abyss.Purchases`.

Why the store could not do what was asked.

```csharp
public record PurchaseFailure
```

## Constructors

### PurchaseFailure

```csharp
public PurchaseFailure(PurchaseError Error, string Message)
```

Why the store could not do what was asked.

**Parameters**

- `Error`: What kind of failure it was.
- `Message`: What happened, for the log rather than the player: in English, as the store said it.

## Properties

### Error

```csharp
public PurchaseError Error { get; init; }
```

What kind of failure it was.

### Message

```csharp
public string Message { get; init; }
```

What happened, for the log rather than the player: in English, as the store said it.

### CanRetry

```csharp
public bool CanRetry { get; init; }
```

Whether asking again later can work, as the store says: by default where it couldn't be reached, or the product was being bought.

## Methods

### ToString

```csharp
public override string ToString()
```

The kind and what happened.
