# AssetAddress

Class in `Abyss.Core`, from `Abyss.Core`.

What an addressable file is loaded by: its address, which a game names it by wherever the file is, and the labels it is found by among others.

```csharp
public sealed class AssetAddress : IEquatable<AssetAddress>
```

## Remarks

**Kept in the file's sidecar**, beside its identity, so moving or renaming the file keeps both; see [`AssetDatabase.SetAddress`](abyss.core.assetdatabase.md#setaddress). A file with none is not addressable, and is loaded by its path.

**An address is matched exactly**, letter for letter and case for case, as a label is. It may not hold `#`, which is what names a piece of a file after its address - `pyramid#Mesh0/Primitive0` - as it does after a path.

**Its group is the pack it is built into**: [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup), the game's main pack, unless it is put in another; see [`AddressableSettings`](abyss.core.addressablesettings.md).

## Constructors

### AssetAddress

```csharp
public AssetAddress(string address, IEnumerable<string>? labels = null, string? group = null)
```

An address, its labels and its group; the labels trimmed, each once, in order.

**Parameters**

- `address`: The address, which [`AssetAddress.Problem`](abyss.core.assetaddress.md#problem) finds nothing wrong with.
- `labels`: The labels, if any.
- `group`: The group, trimmed; [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup) for null or nothing.

**Exceptions**

- `ArgumentException`: The address is not one; see [`AssetAddress.Problem`](abyss.core.assetaddress.md#problem).

## Properties

### Address

```csharp
public string Address { get; }
```

What a game loads the file by.

### Labels

```csharp
public IReadOnlyList<string> Labels { get; }
```

What it is found by with others, in order; none for none.

### Group

```csharp
public string Group { get; }
```

The group it is built into the pack of: [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup), or another.

### InDefault

```csharp
public bool InDefault { get; }
```

Whether it is in the main pack's group, [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup).

## Methods

### Problem

```csharp
public static string? Problem(string address)
```

What is wrong with an address, or null for nothing.

**Parameters**

- `address`: The address as it would be kept.

### Simplified

```csharp
public static string Simplified(string path)
```

The address a path is simplified to: the file's name, its folders and extension taken off.

**Parameters**

- `path`: The file's path: `prefabs/enemy.prefab` is `enemy`.

### With

```csharp
public AssetAddress With(IEnumerable<string> labels)
```

The same address and group with `labels` in place of its own.

**Parameters**

- `labels`

### At

```csharp
public AssetAddress At(string address)
```

The same labels and group under `address`.

**Parameters**

- `address`

### In

```csharp
public AssetAddress In(string group)
```

The same address and labels in `group`.

**Parameters**

- `group`

### Equals

```csharp
public bool Equals(AssetAddress? other)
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

The address, its labels after it, and its group if it is not the default.

## Constants

### DefaultGroup

```csharp
public const string DefaultGroup = "Default"
```

The group what says none is in: the game's main pack.
