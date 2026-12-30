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

### FormerNames

```csharp
public IReadOnlyList<string> FormerNames { get; init; }
```

The names the member had ([`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md) on it), which a file written before it was renamed holds it by; empty for none.

## Methods

### Equals

```csharp
public bool Equals(FieldChoice other)
```

Whether both are the same member: the same name, number and former names, in order.

**Parameters**

- `other`: The other member.

### GetHashCode

```csharp
public override int GetHashCode()
```
