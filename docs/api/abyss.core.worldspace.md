# WorldSpace

Class in `Abyss.Core`, from `Abyss.Core`.

Where an entity is in the world, how it is turned and how large it is, read out of its [`GlobalTransform`](abyss.core.globaltransform.md).

```csharp
public static class WorldSpace
```

## Remarks

A [`GlobalTransform`](abyss.core.globaltransform.md) is a matrix, so its rotation and scale are taken apart from its axes the way Bevy's `GlobalTransform::to_scale_rotation_translation` does it: each axis's length is its scale, and the axes, each made one long, are its rotation. The numbers are glam's, sign included, so C\# reads the same rotation the engine draws.

**A mirrored entity has a negative X scale**, whichever axis its own [`Transform`](abyss.core.transform.md) mirrors. A matrix only records that it is mirrored, not on which axis, and glam puts the minus on X. An entity scaled (1, -1, 1) reads back as (-1, 1, 1) turned half round Z, which places every point in the same spot.

**Under a parent scaled unevenly**, a turned child's axes are no longer square to each other, and no rotation and scale make them exactly. The rotation is then a close one, as Bevy's is.

An axis with no length, as a scale of 0 makes, is taken as square to the other two, so a flattened entity still reads as turned. With two or three of them there is nothing to read the rotation from, and it is the identity.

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
