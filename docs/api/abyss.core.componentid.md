# ComponentId

Record struct in `Abyss.Core`, from `Abyss.Core`.

An untyped component id, as the native core knows it.

```csharp
public readonly record struct ComponentId
```

## Constructors

### ComponentId

```csharp
public ComponentId(uint Value)
```

An untyped component id, as the native core knows it.

**Parameters**

- `Value`: The Bevy component id.

## Properties

### Value

```csharp
public uint Value { get; init; }
```

The Bevy component id.
