# AssetGuid

Struct in `Abyss.Core`, from `Abyss.Core`.

A file's identity, which outlives where the file happens to sit.

```csharp
public readonly struct AssetGuid
```

## Remarks

Unlike a [`MeshId`](abyss.core.meshid.md), [`MaterialId`](abyss.core.materialid.md) or [`ImageId`](abyss.core.imageid.md), indices one world built, it means nothing at runtime and everything in a file: what a scene writes of a model and still finds after it moved. Held as two halves of eight bytes, a `Guid`'s bytes read little-endian, so a struct holding one ([`PrefabRef`](abyss.core.prefabref.md), [`LocalizedString`](abyss.core.localizedstring.md)) is laid out as two numbers.

## Constructors

### AssetGuid

```csharp
public AssetGuid(Guid value)
```

The identity `value` is, minted once and never changed.

**Parameters**

- `value`

## Properties

### None

```csharp
public static AssetGuid None { get; }
```

The identity that names nothing.

### Value

```csharp
public Guid Value { get; }
```

The identity, as a `Guid`.

### Known

```csharp
public bool Known { get; }
```

Whether this names anything.

### Low

```csharp
public ulong Low { get; }
```

Its first eight bytes, as a field that names an asset holds them.

### High

```csharp
public ulong High { get; }
```

Its last eight bytes, as a field that names an asset holds them.

## Methods

### FromHalves

```csharp
public static AssetGuid FromHalves(ulong low, ulong high)
```

The identity of the two halves a field holds.

**Parameters**

- `low`
- `high`

### OfPart

```csharp
public static AssetGuid OfPart(AssetGuid file, string label)
```

The identity of what an importer made of the file `file` under `label`, `items.csv#Sword`: the same at every build and wherever the file moves, so a reference to it holds as a file's does.

**Parameters**

- `file`: The identity of the file imported.
- `label`: What the import called it among what it made.

### Equals

```csharp
public bool Equals(AssetGuid other)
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

The form a file carries: thirty-two hex digits, no braces and no dashes.

### Parse

```csharp
public static AssetGuid Parse(string? text)
```

Reads one back, or [`AssetGuid.None`](abyss.core.assetguid.md#none) if the text is not one.

**Parameters**

- `text`: The text to read.

## Operators

### operator ==

```csharp
public static bool operator ==(AssetGuid left, AssetGuid right)
```

Two names of one identity.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(AssetGuid left, AssetGuid right)
```

Two names of different identities.

**Parameters**

- `left`
- `right`
