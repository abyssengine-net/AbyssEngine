# ProductKey

Record struct in `Abyss.Purchases`, from `Abyss.Purchases`.

A product of Project Settings \> Purchases as code names it: `Products.Gems100`, one of the keys the game's build makes of the list, named by each product's [`ProductDefinition.Name`](abyss.purchases.productdefinition.md#name).

```csharp
public readonly record struct ProductKey
```

## Constructors

### ProductKey

```csharp
public ProductKey(string Name)
```

A product of Project Settings \> Purchases as code names it: `Products.Gems100`, one of the keys the game's build makes of the list, named by each product's [`ProductDefinition.Name`](abyss.purchases.productdefinition.md#name).

**Parameters**

- `Name`: Its name, as the list has it.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name, as the list has it.

## Methods

### ToString

```csharp
public override string ToString()
```

Its name.
