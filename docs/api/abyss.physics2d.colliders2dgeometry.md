# Colliders2DGeometry

Class in `Abyss.Physics2D`, from `Abyss.Physics2D`.

The static 2D colliders as convex outlines, for scene-derived data the editor computes without physics of its own, such as a 2D navmesh's floor minus what they cover. Registers itself as the engine's [`IStaticGeometry2D`](abyss.core.istaticgeometry2d.md) world service.

```csharp
public sealed class Colliders2DGeometry : IPlugin, IStaticGeometry2D
```

## Remarks

Static means ground (a collider with no Rigidbody 2D on its entity or above it) or a collider whose nearest Rigidbody 2D is Static; triggers collide with nothing and are left out. Each shape is as Physics 2D builds it, placed by its entity's GlobalTransform: a box is its four corners, or eight around rounded corners; a circle eight corners around it, its radius scaled by the larger of the entity's X and Y scale; a capsule four corners around each end; a polygon the convex pieces Physics 2D cuts it into; and an edge a thin strip per segment.

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

### StaticOutlines

```csharp
public IReadOnlyList<Vector2[]> StaticOutlines(World world, IReadOnlyCollection<ulong> entities)
```

**Parameters**

- `world`
- `entities`

### MeetsTiles

```csharp
public bool MeetsTiles(World world, ulong entity)
```

**Parameters**

- `world`
- `entity`
