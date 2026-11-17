# QueryFilter

Struct in `Abyss.Core`, from `Abyss.Core`.

A presence constraint that narrows which entities a query matches, without producing a column.

```csharp
public readonly struct QueryFilter
```

## Remarks

Two systems writing `Position` over provably disjoint entities do not conflict, but the conflict analysis proves it only from `With`/`Without`; without filters every writer conflicts with every other.

## Properties

### Component

```csharp
public ComponentId Component { get; }
```

The component being constrained.

### Kind

```csharp
public FilterKind Kind { get; }
```

Whether the component must be present or absent.
