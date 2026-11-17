# PlacedTile

Record struct in `Abyss.Core`, from `Abyss.Core`.

A tile and the cell it goes in: how many tiles along X and up Y from its Tilemap's origin.

```csharp
public readonly record struct PlacedTile
```

## Constructors

### PlacedTile

```csharp
public PlacedTile(int X, int Y, Tile Tile)
```

A tile and the cell it goes in: how many tiles along X and up Y from its Tilemap's origin.

**Parameters**

- `X`: How many tiles along X.
- `Y`: How many tiles up Y.
- `Tile`: What the cell holds.

## Properties

### X

```csharp
public int X { get; init; }
```

How many tiles along X.

### Y

```csharp
public int Y { get; init; }
```

How many tiles up Y.

### Tile

```csharp
public Tile Tile { get; init; }
```

What the cell holds.
