# QueryTerm

Struct in `Abyss.Core`, from `Abyss.Core`.

One component a query touches, and how.

```csharp
public readonly struct QueryTerm
```

## Properties

### Component

```csharp
public ComponentId Component { get; }
```

The component this term selects.

### Access

```csharp
public ComponentAccess Access { get; }
```

Whether the system intends to write to it.
