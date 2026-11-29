# WorldSpace

Class in `Abyss.Core`, from `Abyss.Core`.

An entity's world position, rotation and scale, read from its [`GlobalTransform`](abyss.core.globaltransform.md).

```csharp
public static class WorldSpace
```

## Remarks

A [`GlobalTransform`](abyss.core.globaltransform.md) is a matrix, so its rotation and scale are extracted from its axes as Bevy's `GlobalTransform::to_scale_rotation_translation` does: each axis's length is its scale, and the normalized axes are the rotation. The numbers match glam's, sign included, so C\# reads the rotation the engine draws.

A mirrored entity has a negative X scale, whichever axis its [`Transform`](abyss.core.transform.md) mirrors: a matrix records only that it is mirrored, not along which axis, and glam puts the sign on X. An entity scaled (1, -1, 1) reads back as (-1, 1, 1) rotated half a turn about Z, which places every point the same.

Under an unevenly scaled parent, a rotated child's axes are no longer perpendicular, and no rotation and scale reproduce them exactly; the rotation is then an approximation, as Bevy's is. An axis of zero length (a scale of 0) is treated as perpendicular to the other two, so a flattened entity still reports its rotation; with two or three such axes there is nothing to read it from, and it is the identity.

## Methods

### Position

```csharp
public static Vector3 Position(in GlobalTransform placed)
```

Where an entity is in the world.

**Parameters**

- `placed`: Its world transform.

### Rotation

```csharp
public static Quaternion Rotation(in GlobalTransform placed)
```

How an entity is turned in the world.

**Parameters**

- `placed`: Its world transform.

### Scale

```csharp
public static Vector3 Scale(in GlobalTransform placed)
```

How large an entity is along each of its axes in the world, X negative where it is mirrored.

**Parameters**

- `placed`: Its world transform.

### Decompose

```csharp
public static void Decompose(in GlobalTransform placed, out Vector3 scale, out Quaternion rotation, out Vector3 position)
```

Takes a world transform apart into its scale, rotation and position. Scaling, then turning, then moving by them places every point where the transform does.

**Parameters**

- `placed`: The world transform.
- `scale`: How large it is along each of its axes, X negative where it is mirrored.
- `rotation`: How it is turned.
- `position`: Where it is.
