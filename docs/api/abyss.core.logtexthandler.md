# LogTextHandler

Struct in `Abyss.Core`, from `Abyss.Core`.

What [`Log.Info`](abyss.core.log.md#info-1) and its neighbors are given in place of a string: an interpolated string's pieces, written into a buffer it borrows as the compiler hands them over, so a message makes no garbage.

```csharp
public ref struct LogTextHandler
```

## Remarks

Written by the compiler, never by hand: `Log.Info($"Score: {score}")`. A value that formats itself into a span - every number, a `DateTime`, a `Guid` - is written straight into the buffer, in its format and the current culture, as a string's interpolation writes it; anything else is written as its `ToString` says.

## Constructors

### LogTextHandler

```csharp
public LogTextHandler(int literalLength, int formattedCount)
```

Borrows a buffer as big as the pieces are likely to need; called by the compiler.

**Parameters**

- `literalLength`: How long the text written between the holes is.
- `formattedCount`: How many holes there are.

## Methods

### AppendLiteral

```csharp
public void AppendLiteral(string value)
```

Writes text between the holes.

**Parameters**

- `value`

### AppendFormatted

```csharp
public void AppendFormatted(scoped ReadOnlySpan<char> value)
```

Writes text.

**Parameters**

- `value`

### AppendFormatted

```csharp
public void AppendFormatted(scoped ReadOnlySpan<char> value, int alignment = 0, string? format = null)
```

Writes text, padded to `alignment` characters: on the left where it is positive.

**Parameters**

- `value`
- `alignment`
- `format`

### AppendFormatted

```csharp
public void AppendFormatted(string? value)
```

Writes text.

**Parameters**

- `value`

### AppendFormatted

```csharp
public void AppendFormatted(string? value, int alignment = 0, string? format = null)
```

Writes text, padded to `alignment` characters: on the left where it is positive.

**Parameters**

- `value`
- `alignment`
- `format`

### AppendFormatted\<T\>

```csharp
public void AppendFormatted<T>(T value)
```

Writes a value.

**Type parameters**

- `T`

**Parameters**

- `value`

### AppendFormatted\<T\>

```csharp
public void AppendFormatted<T>(T value, string? format)
```

Writes a value in `format`: `{seconds:F1}`. A number is read where it lies, never boxed, even unoptimized; anything else that formats into a span is asked as the runtime's handler asks.

**Type parameters**

- `T`

**Parameters**

- `value`
- `format`

### AppendFormatted\<T\>

```csharp
public void AppendFormatted<T>(T value, int alignment)
```

Writes a value padded to `alignment` characters: on the left where it is positive.

**Type parameters**

- `T`

**Parameters**

- `value`
- `alignment`

### AppendFormatted\<T\>

```csharp
public void AppendFormatted<T>(T value, int alignment, string? format)
```

Writes a value in `format`, padded to `alignment` characters: on the left where it is positive.

**Type parameters**

- `T`

**Parameters**

- `value`
- `alignment`
- `format`
