# LocalizedString

Struct in `Abyss.Core`, from `Abyss.Core`.

A game string a component refers to: a string table entry, given in the player's language by [`Localization.Text`](abyss.core.localization.md#text-2). Its Inspector slot picks it as Localize does for a UI text, and code assigns a key: `Label = Strings.Menu.Play`.

```csharp
public readonly struct LocalizedString
```

## Remarks

It stores the table's and entry's identities, never their names, so renaming either breaks nothing; a scene writes the entry's name beside them for readers. It is twenty-four bytes, described as one field of three integers (the table identity's first and last eight bytes, as [`PrefabRef`](abyss.core.prefabref.md) stores a prefab's, then the entry's), so a component holding one is copied, written and read like any other.

## Constructors

### LocalizedString

```csharp
public LocalizedString(AssetGuid table, uint entry)
```

The entry `entry` of the table of identity `table`.

**Parameters**

- `table`
- `entry`

### LocalizedString

```csharp
public LocalizedString(ulong low, ulong high, ulong entry)
```

A string made of the three numbers it is held as.

**Parameters**

- `low`: The table's identity's first eight bytes, little-endian.
- `high`: Its last eight.
- `entry`: The entry's identity.

## Properties

### None

```csharp
public static LocalizedString None { get; }
```

No string.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether this names no string.

### Table

```csharp
public AssetGuid Table { get; }
```

The table's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for none.

### Entry

```csharp
public uint Entry { get; }
```

The entry's identity in its table.

### Low

```csharp
public ulong Low { get; }
```

The table's identity's first eight bytes, as the field's first number holds them.

### High

```csharp
public ulong High { get; }
```

Its last eight, as the field's second number holds them.

## Methods

### Equals

```csharp
public bool Equals(LocalizedString other)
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

### ToString

```csharp
public override string ToString()
```

The table's identity and the entry's, or `none`.

## Operators

### implicit operator LocalizedString

```csharp
public static implicit operator LocalizedString(StringKey key)
```

The string a key names, its name left behind: `Label = Strings.Menu.Play`.

**Parameters**

- `key`

### operator ==

```csharp
public static bool operator ==(LocalizedString left, LocalizedString right)
```

Two references to one string.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(LocalizedString left, LocalizedString right)
```

Two references to different strings.

**Parameters**

- `left`
- `right`
