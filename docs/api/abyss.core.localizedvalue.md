# LocalizedValue

Struct in `Abyss.Core`, from `Abyss.Core`.

What a string's argument gives - a number, a date, a length of time or a text - made from it as it is: what each parameter of a string the build writes takes, `Strings.Hud.Coins(coins)`, and what an argument holds with its name ([`LocalizedArgument`](abyss.core.localizedargument.md)).

```csharp
public readonly struct LocalizedValue
```

## Remarks

A number, a date or a length of time is held as it is and written straight into what the engine reads as a string is filled in, so filling one in every frame makes no text of it; [`LocalizedValue.ToString`](abyss.core.localizedvalue.md#tostring) makes that text only when asked.

## Constructors

### LocalizedValue

```csharp
public LocalizedValue(string value, ArgumentKind kind)
```

A value as text and the kind of value it is.

**Parameters**

- `value`: A number as C\# writes one with no culture's, `1234.5`; a date as `2026-12-31T15:45:30`; a length of time as its seconds; or a text.
- `kind`: What kind of value it is.

## Properties

### Kind

```csharp
public ArgumentKind Kind { get; }
```

What kind of value it is.

## Methods

### ToString

```csharp
public override string ToString()
```

What it gives, as text: a number as C\# writes it with no culture's, which also picks a plural form.

## Operators

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(int value)
```

A whole number, written as the language writes numbers.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(long value)
```

A whole number, written as the language writes numbers.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(float value)
```

A number with a fraction, as short as writes it exactly, written as the language writes numbers.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(double value)
```

A number with a fraction, as short as writes it exactly, written as the language writes numbers.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(decimal value)
```

A decimal number, its places as it has them, written as the language writes numbers.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(DateTime value)
```

A date and time of day, in the player's time: one in UTC is turned into theirs.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(DateTimeOffset value)
```

A moment, in the player's time.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(TimeSpan value)
```

A length of time.

**Parameters**

- `value`

### implicit operator LocalizedValue

```csharp
public static implicit operator LocalizedValue(string value)
```

A text, written as it is.

**Parameters**

- `value`

**Exceptions**

- `ArgumentNullException`: It is null.
