# AssetCatalog

Class in `Abyss.Core`, from `Abyss.Core`.

What a pack says about the assets it holds, besides their bytes: each one's path and identity, and each addressable one's address and labels.

```csharp
public sealed class AssetCatalog
```

## Remarks

It is how a built game, which has no folders or sidecars to read, finds an asset: by an address the game names, a label it asks for, or the identity a component's [`PrefabRef`](abyss.core.prefabref.md) holds. The editor finds the same things in its [`AssetDatabase`](abyss.core.assetdatabase.md), which this is written from. It is JSON, like the build settings: `abyssCatalog` gives the version, and each asset is an object with its path, its identity and, if addressable, its address and labels.

## Properties

### Empty

```csharp
public static AssetCatalog Empty { get; }
```

A catalog listing nothing: what a pack written before catalogs has.

### Entries

```csharp
public IReadOnlyList<CatalogEntry> Entries { get; }
```

Every asset it lists, in order of their paths.

## Methods

### Of

```csharp
public static AssetCatalog Of(AssetDatabase database, IEnumerable<string> paths)
```

The catalog of the files at `paths`, as `database` knows them.

**Parameters**

- `database`: The project's files: each one's identity, address and labels.
- `paths`: The files to list: what a pack holds.

### Holding

```csharp
public AssetCatalog Holding(IReadOnlySet<string> paths)
```

The same catalog listing only the assets at `paths`: what a pack was given of what it was to hold.

**Parameters**

- `paths`

### PathOf

```csharp
public string? PathOf(AssetGuid id)
```

Where the asset of an identity is, or null for one the catalog does not list.

**Parameters**

- `id`

### IdOf

```csharp
public AssetGuid IdOf(string path)
```

The identity of the asset at a path, or [`AssetGuid.None`](abyss.core.assetguid.md#none) for one the catalog does not list.

**Parameters**

- `path`: The asset's path, as the pack holds it.

### Addressed

```csharp
public string? Addressed(string address)
```

The asset an address names, the first by path where two have one; null for none.

**Parameters**

- `address`: The address, matched exactly.

### Labeled

```csharp
public IReadOnlyList<string> Labeled(string label)
```

The addressable assets with a label, by path, in order of their paths.

**Parameters**

- `label`: The label, matched exactly.

### ToJson

```csharp
public string ToJson()
```

The catalog as the words a pack keeps it in.

### Parse

```csharp
public static AssetCatalog Parse(string json)
```

A catalog from its words.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: The words are not a catalog this build reads.

### Read

```csharp
public static AssetCatalog Read(Pack pack)
```

A catalog out of a pack, or [`AssetCatalog.Empty`](abyss.core.assetcatalog.md#empty) for a pack that holds none.

**Parameters**

- `pack`

**Exceptions**

- `FormatException`: The pack's catalog is not one this build reads.

## Constants

### PathName

```csharp
public const string PathName = "catalog"
```

What a pack calls its catalog; no asset is called so, as every asset has an extension.

### Version

```csharp
public const int Version = 1
```

The version of the catalog's words, so a later one can be refused rather than misread.
