# RemappedMaterial

Record struct in `Abyss.Core`, from `Abyss.Core`.

A material file one of a model's own materials is drawn as instead.

```csharp
public readonly record struct RemappedMaterial
```

## Constructors

### RemappedMaterial

```csharp
public RemappedMaterial(AssetGuid Guid, string Path)
```

A material file one of a model's own materials is drawn as instead.

**Parameters**

- `Guid`: The material file's identity, by which it is found wherever it has moved since.
- `Path`: Where it was, under the asset root, when it was chosen.

## Properties

### Guid

```csharp
public AssetGuid Guid { get; init; }
```

The material file's identity, by which it is found wherever it has moved since.

### Path

```csharp
public string Path { get; init; }
```

Where it was, under the asset root, when it was chosen.
