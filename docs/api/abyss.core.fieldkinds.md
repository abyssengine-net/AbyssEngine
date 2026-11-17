# FieldKinds

Class in `Abyss.Core`, from `Abyss.Core`.

Sizes for [`FieldKind`](abyss.core.fieldkind.md).

```csharp
public static class FieldKinds
```

## Methods

### SizeOf

```csharp
public static int SizeOf(this FieldKind kind)
```

Size of one value of this kind, in bytes.

**Parameters**

- `kind`

### Writable

```csharp
public static bool Writable(this FieldKind kind)
```

Whether a value of this kind can be written: every kind but [`FieldKind.Entity`](abyss.core.fieldkind.md).

**Parameters**

- `kind`

### ClrType

```csharp
public static Type ClrType(this FieldKind kind)
```

The CLR type a field of this kind holds, for checking a caller's type argument.

**Parameters**

- `kind`

### Decode

```csharp
public static FieldValue Decode(this FieldKind kind, ReadOnlySpan<byte> bytes)
```

Reads one value of this kind.

**Parameters**

- `kind`: The kind to read as.
- `bytes`: At least [`FieldKinds.SizeOf`](abyss.core.fieldkinds.md#sizeof) bytes of the field's storage.

**Every field kind is a number**, which makes a generic Inspector possible: it reads a number, shows it and writes one back. A boolean is carried as zero or one; a caller wanting a checkbox asks the kind.

**A whole number is read whole**, all 64 bits of an [`FieldKind.I64`](abyss.core.fieldkind.md) or [`FieldKind.U64`](abyss.core.fieldkind.md), where a double past 2^53 would skip it; see [`FieldValue`](abyss.core.fieldvalue.md).

### Encode

```csharp
public static void Encode(this FieldKind kind, FieldValue value, Span<byte> bytes)
```

Writes a value into one value of this kind.

**Parameters**

- `kind`: The kind to write as.
- `value`: The value to store.
- `bytes`: At least [`FieldKinds.SizeOf`](abyss.core.fieldkinds.md#sizeof) bytes of the field's storage.

Integers are **clamped, not cast**: an out-of-range cast is undefined in C and saturating in .NET, and a drag one pixel too far should not wrap a counter. A whole value is written as itself, every bit; a fraction into an integer is cut toward zero.

### Roundtrip

```csharp
public static FieldValue Roundtrip(this FieldKind kind, FieldValue value)
```

What a value becomes once this kind has stored it.

**Parameters**

- `kind`: The kind that would store it.
- `value`: The value.

0.1 in an [`FieldKind.F32`](abyss.core.fieldkind.md) reads back as 0.100000001490116, and 3.7 in an [`FieldKind.I32`](abyss.core.fieldkind.md) as 3: compare what the world reports against this, not the original, or a write that landed looks lost.
