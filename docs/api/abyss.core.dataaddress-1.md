# DataAddress\<T\>

Class in `Abyss.Core`, from `Abyss.Core`.

A data asset's key, typed by its kind, which [`World.Data`](abyss.core.world.md#datat-1) reads: a `.asset` file's, or one an importer made of a file's, `Addresses.Items.Data.Sword`.

```csharp
public class DataAddress<T> : AssetKey where T : unmanaged
```

## Type parameters

- `T`: The kind of data asset, a struct marked [`DataAssetAttribute`](abyss.core.dataassetattribute.md).

## Constructors

### DataAddress

```csharp
public DataAddress(string address, string? id = null)
```

A key for the asset at `address`, of the identity `id`.

**Parameters**

- `address`: What it is loaded by: `scenes/moons.scene`, `fox#Walk`.
- `id`: Its identity, as its sidecar writes it; null for none, when it is found by its address alone.

## Methods

### FromId

```csharp
public static DataAddress<T> FromId(AssetGuid id)
```

The key of the data asset of the identity `id`, a file's or one an importer made: one saved, made again.

**Parameters**

- `id`

**Exceptions**

- `ArgumentException`: The identity is none.
