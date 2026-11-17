# FieldValue

Struct in `Abyss.Core`, from `Abyss.Core`.

One value of a component's field: a number, or a whole number held exactly in 64 bits.

```csharp
public readonly struct FieldValue
```

## Remarks

**A double holds every number a field holds but not every whole one:** past 2^53 it skips integers, so a 64-bit counter, hash or tick count would silently come back as a neighbor. A whole number is kept as its 64 bits, signed or not, a fraction as its double, each written as itself.

[`FieldValue.Number`](abyss.core.fieldvalue.md#number) is the value as a double, for what only shows or compares; a double converts to a value implicitly.

## Properties

### IsWhole

```csharp
public bool IsWhole { get; }
```

Whether this is a whole number held exactly, rather than a double.

### Number

```csharp
public double Number { get; }
```

The value as a double: itself for a fraction, and for a whole number the nearest double, which past 2^53 is not always the number.

## Methods

### Of

```csharp
public static FieldValue Of(double number)
```

A fractional value, or a whole one carried as a double.

**Parameters**

- `number`

### Whole

```csharp
public static FieldValue Whole(long whole)
```

A whole number, exactly.

**Parameters**

- `whole`

### Whole

```csharp
public static FieldValue Whole(ulong whole)
```

A whole number with no sign, exactly.

**Parameters**

- `whole`

### ToInt64

```csharp
public long ToInt64(long least = -9223372036854775808, long most = 9223372036854775807)
```

The value as a whole number within `least` and `most`: exactly, where it is whole, and rounded toward zero from the double where it is not, as a field of an integer kind has always stored a fraction. Clamped, not wrapped.

**Parameters**

- `least`
- `most`

### ToUInt64

```csharp
public ulong ToUInt64(ulong most = 18446744073709551615)
```

The value as a whole number with no sign, at most `most`: exactly, where it is whole and not negative, and from the double where it is a fraction. Clamped, not wrapped.

**Parameters**

- `most`

### Equals

```csharp
public bool Equals(FieldValue other)
```

**Parameters**

- `other`

### Equals

```csharp
public override bool Equals(object? obj)
```

**Parameters**

- `obj`

### GetHashCode

```csharp
public override int GetHashCode()
```

As a double, so a whole number and the double it equals hash alike.

### ToString

```csharp
public override string ToString()
```

The number as a file writes it: a whole one as its digits, a fraction as the shortest text that reads back as itself.

## Operators

### implicit operator FieldValue

```csharp
public static implicit operator FieldValue(double number)
```

A double is a value, so code writing fractions needs no conversion.

**Parameters**

- `number`

### explicit operator double

```csharp
public static explicit operator double(FieldValue value)
```

The value as a double, which past 2^53 is not every whole number; see [`FieldValue.Number`](abyss.core.fieldvalue.md#number).

**Parameters**

- `value`

### operator ==

```csharp
public static bool operator ==(FieldValue left, FieldValue right)
```

Two values are the same number: exactly, where both are whole, and as doubles where either is not.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(FieldValue left, FieldValue right)
```

Two values are different numbers.

**Parameters**

- `left`
- `right`
