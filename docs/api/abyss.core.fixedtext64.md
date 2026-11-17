# FixedText64

Struct in `Abyss.Core`, from `Abyss.Core`.

Text of up to 64 bytes a struct holds in itself (an item's name in a data asset, a label in a component), as plain data: its UTF-8 and zeros after. The Inspector shows a box to type in; a scene and a data asset's file write it as text.

```csharp
public struct FixedText64
```

## Remarks

Made from a string, `FixedText64 name = "Sword";`, read back with [`FixedText64.ToString`](abyss.core.fixedtext64.md#tostring). A string over 64 bytes is refused, not cut: a letter outside ASCII takes two to four.

## Constructors

### FixedText64

```csharp
public FixedText64(string? text)
```

Holds `text`.

**Parameters**

- `text`

**Exceptions**

- `ArgumentException`: It takes more than [`FixedText64.Capacity`](abyss.core.fixedtext64.md#capacity) bytes, or holds a zero.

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
public readonly bool Equals(FixedText64 other)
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
public static implicit operator string(FixedText64 text)
```

The text `text` holds.

**Parameters**

- `text`

### implicit operator FixedText64

```csharp
public static implicit operator FixedText64(string? text)
```

Holds `text`.

**Parameters**

- `text`

**Exceptions**

- `ArgumentException`: It takes more than [`FixedText64.Capacity`](abyss.core.fixedtext64.md#capacity) bytes, or holds a zero.

### operator ==

```csharp
public static bool operator ==(FixedText64 left, FixedText64 right)
```

Whether two hold the same text.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(FixedText64 left, FixedText64 right)
```

Whether two hold other text.

**Parameters**

- `left`
- `right`

## Constants

### Capacity

```csharp
public const int Capacity = 64
```

How many bytes of UTF-8 it has room for.
