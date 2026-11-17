# CatalogEntry

Record in `Abyss.Core`, from `Abyss.Core`.

One asset a catalog lists: where it is, who it is, and what it is loaded by if it is addressable.

```csharp
public record CatalogEntry
```

## Constructors

### CatalogEntry

```csharp
public CatalogEntry(string Path, AssetGuid Id, AssetAddress? Address)
```

One asset a catalog lists: where it is, who it is, and what it is loaded by if it is addressable.

**Parameters**

- `Path`: Its path under the assets, as the pack names it.
- `Id`: Its identity.
- `Address`: Its address and labels, or null for an asset that is not addressable.

## Properties

### Path

```csharp
public string Path { get; init; }
```

Its path under the assets, as the pack names it.

### Id

```csharp
public AssetGuid Id { get; init; }
```

Its identity.

### Address

```csharp
public AssetAddress? Address { get; init; }
```

Its address and labels, or null for an asset that is not addressable.
