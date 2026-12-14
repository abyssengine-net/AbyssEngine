# Physics3DGizmos

Class in `Abyss.Physics3D`, from `Abyss.Physics3D`.

The wireframes of the colliders of what is picked, in the Scene view, as the editor draws them while editing and while playing: a box's edges, a sphere's three circles, a capsule's and a cylinder's end circles and outlines, a mesh's triangles or its hull's edges as physics will meet it, in collider green, where the entity's GlobalTransform puts them.

```csharp
public sealed class Physics3DGizmos : IPlugin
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

What colliders are drawn in: collider green, \#91F48B.
