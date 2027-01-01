# MaterialSlotName

Record in `Abyss.Core`, from `Abyss.Core`.

One of a model's materials, as the model's sidecar keeps it for the key the build writes of it: `Addresses.Models.Door.Materials.Stone`.

```csharp
public record MaterialSlotName
```

## Constructors

### MaterialSlotName

```csharp
public MaterialSlotName(string Label, string? Name)
```

One of a model's materials, as the model's sidecar keeps it for the key the build writes of it: `Addresses.Models.Door.Materials.Stone`.

**Parameters**

- `Label`: `Materials/Stone`, what a load names it by after the model's path.
- `Name`: What the model calls it; null for one it names nothing, which its Materials section calls by its label's name, `Material0`.

## Properties

### Label

```csharp
public string Label { get; init; }
```

`Materials/Stone`, what a load names it by after the model's path.

### Name

```csharp
public string? Name { get; init; }
```

What the model calls it; null for one it names nothing, which its Materials section calls by its label's name, `Material0`.

## Methods

### Of

```csharp
public static IReadOnlyList<MaterialSlotName> Of(ModelDescription described)
```

Every material of a model, in its order, as its import describes them.

**Parameters**

- `described`
