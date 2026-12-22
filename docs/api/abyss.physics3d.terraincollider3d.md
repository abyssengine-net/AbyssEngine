# TerrainCollider3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

The ground of the entity's own Terrain, as what it meets things with: every one of its heights, as drawn, scaled, turned and flipped with the entity. Ground, or on a body that moves only as it is moved; on a Dynamic body it meets nothing, a terrain having no inside to weigh, which the Inspector says, and so where the entity has no Terrain.

```csharp
public struct TerrainCollider3D
```

## Remarks

The ground is made a shape once, and again only as it changes: as its file is read anew, or the Terrain's Size changes. It meets things from above alone, so what is under it falls on.

## Fields

### Material

```csharp
public AssetRef<PhysicsMaterial3D> Material
```

What it is made of; none for Physics 3D's settings' default.
