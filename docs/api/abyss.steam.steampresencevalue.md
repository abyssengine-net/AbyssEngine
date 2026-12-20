# SteamPresenceValue

Struct in `Abyss.Steam`, from `Abyss.Steam`.

A value rich presence shows: `%level%` in a token's text in Steamworks gives way to the value named `level`. Made from a name and a text or a whole number: `("level", 3)`, `("difficulty", "Hard")`.

```csharp
public readonly struct SteamPresenceValue
```

## Remarks

A friend reads it as it is, in whatever language: a number is written as C\# writes one with no culture's, and a word to translate is the name of a token itself, which the text nests as `{#Difficulty_%difficulty%}`. A whole number is held as it is, so showing one every frame makes no text of it.

## Constructors

### SteamPresenceValue

```csharp
public SteamPresenceValue(string name, string text)
```

A value of a name and the text it shows.

**Parameters**

- `name`: Its name, as the token's text writes it between percent signs.
- `text`: What it shows.

### SteamPresenceValue

```csharp
public SteamPresenceValue(string name, long number)
```

A value of a name and the whole number it shows.

**Parameters**

- `name`: Its name, as the token's text writes it between percent signs.
- `number`: What it shows.

## Properties

### Name

```csharp
public string Name { get; }
```

Its name: its key in Steam, written `%name%` in a token's text.

### Text

```csharp
public string Text { get; }
```

What it shows, as text: a number as C\# writes it with no culture's, `1234`.

## Methods

### Equals

```csharp
public bool Equals(SteamPresenceValue other)
```

Whether `other` has the same name and shows the same.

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

### ToString

```csharp
public override string ToString()
```

Its name and what it shows: `level=3`.

## Operators

### implicit operator SteamPresenceValue

```csharp
public static implicit operator SteamPresenceValue((string Name, string Text) value)
```

A text, shown as it is.

**Parameters**

- `value`

### implicit operator SteamPresenceValue

```csharp
public static implicit operator SteamPresenceValue((string Name, int Number) value)
```

A whole number.

**Parameters**

- `value`

### implicit operator SteamPresenceValue

```csharp
public static implicit operator SteamPresenceValue((string Name, long Number) value)
```

A whole number.

**Parameters**

- `value`

### operator ==

```csharp
public static bool operator ==(SteamPresenceValue left, SteamPresenceValue right)
```

Whether two values are alike.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(SteamPresenceValue left, SteamPresenceValue right)
```

Whether two values differ.

**Parameters**

- `left`
- `right`
