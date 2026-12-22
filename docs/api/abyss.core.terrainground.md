# TerrainGround

Class in `Abyss.Core`, from `Abyss.Core`.

A Terrain's ground as [`WorldTerrains.Ground`](abyss.core.worldterrains.md#ground) read it: how large it is and its heights, in the terrain's own units, its entity's origin in the middle of its lowest ground.

```csharp
public sealed class TerrainGround
```

## Remarks

Its heights are a square grid of [`TerrainGround.Resolution`](abyss.core.terrainground.md#resolution) samples a side, sample `(i, j)` `i` along X and `j` along Z, `(0, 0)` at its corner toward -X and -Z. Between samples each cell is two triangles parted by the diagonal from its `(i, j)` corner to its `(i + 1, j + 1)` one, as it is drawn up close and as Physics 3D meets it.

## Properties

### Version

```csharp
public ulong Version { get; }
```

Its version, as [`WorldTerrains.GroundVersion`](abyss.core.worldterrains.md#groundversion) says it.

### Resolution

```csharp
public int Resolution { get; }
```

How many samples a side its heights are: one more than a power of two, 129 to 2049.

### Size

```csharp
public Vector3 Size { get; }
```

How wide it is along X, how high its highest ground can stand, and how long it is along Z.

### Heights

```csharp
public ReadOnlySpan<ushort> Heights { get; }
```

Its heights, row by row from `(0, 0)`, each row along X: 0 at its lowest ground, 65535 at [`TerrainGround.Size`](abyss.core.terrainground.md#size)'s Y.

## Methods

### PointAt

```csharp
public Vector3 PointAt(int i, int j)
```

Where sample `(i, j)` is, in the terrain's own units.

**Parameters**

- `i`
- `j`

**Exceptions**

- `ArgumentOutOfRangeException`: A sample off its grid.

### Triangles

```csharp
public MeshGeometry Triangles(int step = 1)
```

Its ground as triangles in the terrain's own units, each counter-clockwise seen from above: through every `step`th sample along each side and the last, so a larger step is coarser ground of fewer triangles.

**Parameters**

- `step`

**Exceptions**

- `ArgumentOutOfRangeException`: A step less than 1.
