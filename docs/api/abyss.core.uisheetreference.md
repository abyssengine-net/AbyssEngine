# UiSheetReference

Record in `Abyss.Core`, from `Abyss.Core`.

A stylesheet a document names: by its path under the asset root, and its identity where it is known.

```csharp
public record UiSheetReference
```

## Constructors

### UiSheetReference

```csharp
public UiSheetReference(string Path, AssetGuid Id)
```

A stylesheet a document names: by its path under the asset root, and its identity where it is known.

**Parameters**

- `Path`: Where it is under the asset root.
- `Id`: Its identity, which finds it where it has moved; [`AssetGuid.None`](abyss.core.assetguid.md#none) where it is not known.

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

Its identity, which finds it where it has moved; [`AssetGuid.None`](abyss.core.assetguid.md#none) where it is not known.
