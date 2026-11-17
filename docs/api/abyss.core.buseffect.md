# BusEffect

Record in `Abyss.Core`, from `Abyss.Core`.

One effect on a bus of the mix: its kind, whether it is on, and its settings in its kind's order.

```csharp
public record BusEffect
```

## Constructors

### BusEffect

```csharp
public BusEffect(BusEffectKind kind)
```

A new effect of `kind`, on, every setting where it starts.

**Parameters**

- `kind`

## Properties

### Kind

```csharp
public BusEffectKind Kind { get; }
```

What kind it is.

### On

```csharp
public bool On { get; init; }
```

Whether it is on; one off is turned dry.

### Type

```csharp
public BusEffectType Type { get; }
```

Its kind, with its names and settings.

### Values

```csharp
public IReadOnlyList<float> Values { get; }
```

Its settings, in its kind's order.

## Methods

### Get

```csharp
public float? Get(BusEffectValue value)
```

Its setting `value`, or null for one its kind has not.

**Parameters**

- `value`

### With

```csharp
public BusEffect With(BusEffectValue value, float amount)
```

It with its setting `value` at `amount`, kept to its range; itself for a setting its kind has not, or no number.

**Parameters**

- `value`
- `amount`

### Equals

```csharp
public bool Equals(BusEffect? other)
```

Whether two are the same effect: one kind, both on or off, every setting the same.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
