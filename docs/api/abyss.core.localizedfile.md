# LocalizedFile

Record struct in `Abyss.Core`, from `Abyss.Core`.

A file a localized asset names: by its path, and by its identity, which finds it where it has moved.

```csharp
public readonly record struct LocalizedFile
```

## Constructors

### LocalizedFile

```csharp
public LocalizedFile(string Path, AssetGuid Id)
```

A file a localized asset names: by its path, and by its identity, which finds it where it has moved.

**Parameters**

- `Path`: Where it is under the asset root.
- `Id`: Its identity, or [`AssetGuid.None`](abyss.core.assetguid.md#none).

## Properties

### Path

```csharp
public string Path { get; init; }
```

Where it is under the asset root.

### Id

```csharp
public AssetGuid Id { get; init; }
```

Its identity, or [`AssetGuid.None`](abyss.core.assetguid.md#none).
