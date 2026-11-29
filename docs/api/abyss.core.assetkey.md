# AssetKey

Class in `Abyss.Core`, from `Abyss.Core`.

An addressable asset as the build names it in a game's code (`Addresses.Scenes.Moons`): its address and identity, typed by asset kind, so passing a clip where a prefab goes is a build error, and so is using a key whose asset was removed.

```csharp
public abstract class AssetKey
```

## Remarks

The build writes a key for each addressable file and each clip of an addressable model, from the assets' sidecars (see `AddressCodeNames` for naming). A key is resolved by identity first, wherever the file is now, then by address, so a file moved or readdressed without rebuilding the game's code is still found.

It is not a string, and has no conversion to one, which would let a key pass where any address is accepted; [`AssetKey.Address`](abyss.core.assetkey.md#address) and [`AssetKey.ToString`](abyss.core.assetkey.md#tostring) give the address. A game's code loads assets only by key: loading by string is a build error (ABYSS026).

To store a reference to an asset (the hat a player bought), save its key's [`AssetKey.Id`](abyss.core.assetkey.md#id), and make a key of its kind from it again: `PrefabAddress.FromId(id)`. The identity belongs to the file permanently, wherever it moves and however it is renamed.

## Properties

### Address

```csharp
public string Address { get; }
```

What it is loaded by, a piece of a file after `#` included.

### Id

```csharp
public AssetGuid Id { get; }
```

The identity of its file; [`AssetGuid.None`](abyss.core.assetguid.md#none) for a key found by its address alone.

## Methods

### ToString

```csharp
public override string ToString()
```
