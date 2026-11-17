# BoneMask

Class in `Abyss.Core`, from `Abyss.Core`.

The bones a layer moves, by their names, as ticked on a model's tree of them.

```csharp
public sealed class BoneMask
```

## Properties

### From

```csharp
public string From { get; set; }
```

The model they were ticked on, by its path: what the editor draws their tree from.

### Model

```csharp
public AssetGuid Model { get; set; }
```

The model's identity, or [`AssetGuid.None`](abyss.core.assetguid.md#none).

### Bones

```csharp
public List<string> Bones { get; }
```

The names of the bones it moves.

## Methods

### Copy

```csharp
public BoneMask Copy()
```

A copy, its bones copied too.
