# SortingLayer

Record in `Abyss.Core`, from `Abyss.Core`.

One sorting layer of a game's, as `settings/sorting.json` holds it.

```csharp
public record SortingLayer
```

## Constructors

### SortingLayer

```csharp
public SortingLayer(uint Id, string Name)
```

One sorting layer of a game's, as `settings/sorting.json` holds it.

**Parameters**

- `Id`: Its identity, which a sprite keeps and which stays with it as it is renamed and moved: [`SortingLayers.Default`](abyss.core.sortinglayers.md#default) for Default.
- `Name`: What it is called, which a game's code finds it by.

## Properties

### Id

```csharp
public uint Id { get; init; }
```

Its identity, which a sprite keeps and which stays with it as it is renamed and moved: [`SortingLayers.Default`](abyss.core.sortinglayers.md#default) for Default.

### Name

```csharp
public string Name { get; init; }
```

What it is called, which a game's code finds it by.
