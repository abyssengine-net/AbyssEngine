# ResourceTerm

Struct in `Abyss.Core`, from `Abyss.Core`.

One resource a system reads or writes.

```csharp
public readonly struct ResourceTerm
```

## Properties

### Resource

```csharp
public ResourceId Resource { get; }
```

The resource this term selects.

### Access

```csharp
public ComponentAccess Access { get; }
```

Whether the system intends to write to it.
