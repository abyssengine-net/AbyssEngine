# WorldTerrains

Struct in `Abyss.Core`, from `Abyss.Core`.

Terrains, as a game reads their ground from its code: the height of an entity's `Terrain`'s ground under a point, which way is up from it there, and which of its layers is most there, all in the world; and its whole ground, as a collider meets it and a navmesh is baked from it.

```csharp
public readonly struct WorldTerrains
```

## Remarks

A terrain spreads along its entity's X and Z and rises along its Y, so a point is read along the terrain's own Y, straight onto its ground below or above it; a point past its edge reads its edge. Its heights are read from its file once and kept: the first read of a terrain may read its file, and every read after it reads what is kept.

## Constructors

### WorldTerrains

```csharp
public WorldTerrains(World world)
```

Terrains, as a game reads their ground from its code: the height of an entity's `Terrain`'s ground under a point, which way is up from it there, and which of its layers is most there, all in the world; and its whole ground, as a collider meets it and a navmesh is baked from it.

**Parameters**

- `world`: The world they are in.

A terrain spreads along its entity's X and Z and rises along its Y, so a point is read along the terrain's own Y, straight onto its ground below or above it; a point past its edge reads its edge. Its heights are read from its file once and kept: the first read of a terrain may read its file, and every read after it reads what is kept.

## Methods

### HeightAt

```csharp
public float HeightAt(ulong entity, Vector3 point)
```

The height in the world of the ground of the Terrain on an entity under `point`: where a line along the terrain's own Y through the point meets it.

**Parameters**

- `entity`
- `point`

**Exceptions**

- `AbyssException`: The id packs no entity, the entity is gone, it carries no Terrain, or its file cannot be read (`AbyssStatus.InvalidTerrain`).

### NormalAt

```csharp
public Vector3 NormalAt(ulong entity, Vector3 point)
```

Which way is up from the ground of the Terrain on an entity under `point`, in the world, a unit long.

**Parameters**

- `entity`
- `point`

**Exceptions**

- `AbyssException`: As [`WorldTerrains.HeightAt`](abyss.core.worldterrains.md#heightat) says.

### LayerAt

```csharp
public int LayerAt(ulong entity, Vector3 point)
```

Which of the Terrain on an entity's layers is most there under `point`, the first 0: what a footstep or a wheel reads to sound or spray as the ground it is on.

**Parameters**

- `entity`
- `point`

**Exceptions**

- `AbyssException`: As [`WorldTerrains.HeightAt`](abyss.core.worldterrains.md#heightat) says.

### GroundVersion

```csharp
public ulong GroundVersion(ulong entity)
```

The version of the ground of the Terrain on an entity, never 0, which changes only as its ground does: as its heights, its size or the file it names change. What a collider of it asks each step, reading the ground again only as this changes.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: As [`WorldTerrains.HeightAt`](abyss.core.worldterrains.md#heightat) says.

### Ground

```csharp
public TerrainGround Ground(ulong entity)
```

The ground of the Terrain on an entity as it is now: its size, its heights and their version, in the terrain's own units, as a collider meets it and a navmesh is baked from it.

**Parameters**

- `entity`

**Exceptions**

- `AbyssException`: As [`WorldTerrains.HeightAt`](abyss.core.worldterrains.md#heightat) says.
