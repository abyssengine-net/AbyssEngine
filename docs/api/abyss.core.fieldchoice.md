# FieldChoice

Record struct in `Abyss.Core`, from `Abyss.Core`.

One value of an enum a field holds: its name as the enum declares it, and its number.

```csharp
public readonly record struct FieldChoice
```

## Constructors

### FieldChoice

```csharp
public FieldChoice(string Name, long Value)
```

One value of an enum a field holds: its name as the enum declares it, and its number.

**Parameters**

- `Name`: The member's name: `Kinematic`.
- `Value`: Its number, as the field holds it; an unsigned enum's past `long.MaxValue` as its bits.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The member's name: `Kinematic`.

### Value

```csharp
public long Value { get; init; }
```

Its number, as the field holds it; an unsigned enum's past `long.MaxValue` as its bits.
