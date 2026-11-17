# ChoiceVariant

Record in `Abyss.Core`, from `Abyss.Core`.

One variant of a [`ComponentChoice`](abyss.core.componentchoice.md), and the value choosing it gives.

```csharp
public record ChoiceVariant
```

## Constructors

### ChoiceVariant

```csharp
public ChoiceVariant(string Name, string? Value)
```

One variant of a [`ComponentChoice`](abyss.core.componentchoice.md), and the value choosing it gives.

**Parameters**

- `Name`: Its name, as the enum declares it.
- `Value`: A value of the enum holding this variant, as JSON, made from what its fields' types make by default, or what a Rust field says it starts as with `@VariantDefault`; null where one of them has no default, so it cannot be chosen from nothing.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name, as the enum declares it.

### Value

```csharp
public string? Value { get; init; }
```

A value of the enum holding this variant, as JSON, made from what its fields' types make by default, or what a Rust field says it starts as with `@VariantDefault`; null where one of them has no default, so it cannot be chosen from nothing.
