# AssetRef\<T\>

Struct in `Abyss.Core`, from `Abyss.Core`.

A reference to a data asset of `T`, by its identity: a slot in the Inspector that takes only those, read with [`World.Data`](abyss.core.world.md#datat). Laid out as a [`PrefabRef`](abyss.core.prefabref.md) is, the identity's two halves.

```csharp
public readonly struct AssetRef<T> where T : unmanaged
```

## Type parameters

- `T`: The kind of data asset, a struct marked [`DataAssetAttribute`](abyss.core.dataassetattribute.md).

## Constructors

### AssetRef

```csharp
public AssetRef(AssetGuid id)
```

A reference to the asset `id`.

**Parameters**

- `id`

### AssetRef

```csharp
public AssetRef(ulong low, ulong high)
```

A reference made of its identity's two halves, as a field holds them.

**Parameters**

- `low`
- `high`

## Properties

### None

```csharp
public static AssetRef<T> None { get; }
```

A reference to nothing.

### IsNone

```csharp
public bool IsNone { get; }
```

Whether it names nothing.

### Id

```csharp
public AssetGuid Id { get; }
```

The identity of the asset it names.

### Low

```csharp
public ulong Low { get; }
```

The identity's first half, as the field holds it.

### High

```csharp
public ulong High { get; }
```

The identity's second half, as the field holds it.

## Methods

### Equals

```csharp
public bool Equals(AssetRef<T> other)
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

## Operators

### operator ==

```csharp
public static bool operator ==(AssetRef<T> left, AssetRef<T> right)
```

Whether two name the same asset.

**Parameters**

- `left`
- `right`

### operator !=

```csharp
public static bool operator !=(AssetRef<T> left, AssetRef<T> right)
```

Whether two name other assets.

**Parameters**

- `left`
- `right`
