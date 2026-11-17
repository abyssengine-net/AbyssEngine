# BakeLanded

Record in `Abyss.Core`, from `Abyss.Core`.

What baking a model made: its import, and what each baker made of it.

```csharp
public record BakeLanded
```

## Constructors

### BakeLanded

```csharp
public BakeLanded(string Artifact, IReadOnlyList<BakedBy> Bakers)
```

What baking a model made: its import, and what each baker made of it.

**Parameters**

- `Artifact`
- `Bakers`

## Properties

### Artifact

```csharp
public string Artifact { get; init; }
```

### Bakers

```csharp
public IReadOnlyList<BakedBy> Bakers { get; init; }
```
