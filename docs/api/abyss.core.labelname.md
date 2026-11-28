# LabelName

Class in `Abyss.Core`, from `Abyss.Core`.

A label addressable assets carry, as the build names it in a game's code - `Labels.Animals` - which [`AssetAccess.LoadPrefabs`](abyss.core.assetaccess.md#loadprefabs) takes: a label no asset carries any more is a build error where it is used.

```csharp
public sealed class LabelName
```

## Constructors

### LabelName

```csharp
public LabelName(string name)
```

The label `name`.

**Parameters**

- `name`: The label, matched exactly.

## Properties

### Name

```csharp
public string Name { get; }
```

The label, as its assets carry it.

## Methods

### ToString

```csharp
public override string ToString()
```
