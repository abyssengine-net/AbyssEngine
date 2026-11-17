# Archetype

Record struct in `Abyss.Core`, from `Abyss.Core`.

A registered set of component types that entities can be created with, given, or stripped of, validated once at setup rather than mid-frame.

```csharp
public readonly record struct Archetype
```

## Constructors

### Archetype

```csharp
public Archetype(uint Value)
```

A registered set of component types that entities can be created with, given, or stripped of, validated once at setup rather than mid-frame.

**Parameters**

- `Value`: The native archetype id.

## Properties

### Value

```csharp
public uint Value { get; init; }
```

The native archetype id.
