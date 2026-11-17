# Placement

Record struct in `Abyss.Core`, from `Abyss.Core`.

Where an entity is in the hierarchy: under which parent, and before which sibling.

```csharp
public readonly record struct Placement
```

## Constructors

### Placement

```csharp
public Placement(ulong Parent, ulong Before)
```

Where an entity is in the hierarchy: under which parent, and before which sibling.

**Parameters**

- `Parent`: Its parent, or zero for none.
- `Before`: The sibling it comes before, or zero for the last.

## Properties

### Parent

```csharp
public ulong Parent { get; init; }
```

Its parent, or zero for none.

### Before

```csharp
public ulong Before { get; init; }
```

The sibling it comes before, or zero for the last.
