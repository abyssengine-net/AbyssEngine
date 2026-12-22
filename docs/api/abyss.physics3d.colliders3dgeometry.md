# Colliders3DGeometry

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

The static colliders as triangles, for scene-derived data the editor computes without physics of its own, such as a navmesh baked from colliders. Registers itself as the engine's [`IStaticGeometry3D`](abyss.core.istaticgeometry3d.md) world service.

```csharp
public sealed class Colliders3DGeometry : IPlugin, IStaticGeometry3D
```

## Remarks

Static means ground (a collider with no Rigidbody 3D on its entity or above it) or a collider whose nearest Rigidbody 3D is Static; triggers collide with nothing and are left out. Each shape is as Physics 3D builds it: a box is its six faces, scaled with its entity; a sphere, a capsule and a cylinder are faces approximating their curves, the radius scaled by the larger scale across, as their shapes are; a mesh collider is its entity's mesh triangles, convex or not; and a terrain collider is two triangles a cell of its entity's Terrain, every one of its heights.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### StaticGeometry

```csharp
public MeshGeometry StaticGeometry(World world, IReadOnlyCollection<ulong> entities)
```

**Parameters**

- `world`
- `entities`
