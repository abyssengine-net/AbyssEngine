# FixedText256

Struct in `Abyss.Core`, from `Abyss.Core`.

Text of up to 256 bytes a struct holds in itself (an item's name in a data asset, a label in a component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene and a data asset's file write it as text.

```csharp
public struct FixedText256
```

## Remarks

Made from a string, `FixedText256 name = "Sword";`, read back with [`FixedText256.ToString`](abyss.core.fixedtext256.md#tostring). A string over 256 bytes is refused, not cut: a letter outside ASCII takes two to four.

## Constructors

### FixedText256

```csharp
public FixedText256(string? text)
```

Holds `text`.

**Parameters**

- `text`

**Exceptions**

- `ArgumentException`: It takes more than [`FixedText256.Capacity`](abyss.core.fixedtext256.md#capacity) bytes, or holds a zero.

## Properties

### Length

```csharp
public readonly int Length { get; }
```

How many bytes the text takes.

### IsEmpty

```csharp
public readonly bool IsEmpty { get; }
```

Whether it holds nothing.

## Methods

### ToString

```csharp
public override readonly string ToString()
```

The text it holds.

### Equals

```csharp
public readonly bool Equals(FixedText256 other)
```

**Parameters**

- `other`

### Equals

```csharp
public override readonly bool Equals(object? obj)
```

**Parameters**

- `obj`

### GetHashCode

```csharp
public override readonly int GetHashCode()
```

## Operators

### implicit operator string

```csharp
public static implicit operator string(FixedText256 text)
```

The text `text` holds.

**Parameters**

- `text`

### implicit operator FixedText256

```csharp
public static implicit operator FixedText256(string? text)
```

Holds `text`.

**Parameters**

- `text`

**Exceptions**

- `ArgumentException`: It takes more than [`FixedText256.Capacity`](abyss.core.fixedtext256.md#capacity) bytes, or holds a zero.

### operator ==

```csharp
public static bool operator ==(FixedText256 left, FixedText256 right)
```

Whether two hold the same text.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(FixedText256 left, FixedText256 right)
```

Whether two hold other text.

**Parameters**

- `left`
- `right`

## Constants

### Capacity

```csharp
public const int Capacity = 256
```

How many bytes of UTF-8 it has room for.
