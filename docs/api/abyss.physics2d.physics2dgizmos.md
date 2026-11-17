# Physics2DGizmos

Class in `Abyss.Physics2D`, from `Abyss.Physics2D`.

The outlines of the colliders of what is picked, in the Scene view, as the editor draws them while editing and while playing: a box's, a circle's, a capsule's, a polygon's corners, an edge's line and a Tilemap's outline, in collider green, where the entity's GlobalTransform puts them.

```csharp
public sealed class Physics2DGizmos : IPlugin
```

## Methods

### Build

```csharp
public void Build(Schedule schedule)
```

**Parameters**

- `schedule`

## Fields

### Green

```csharp
public static readonly Vector4 Green
```

What colliders are outlined in: collider green, \#91F48B.
