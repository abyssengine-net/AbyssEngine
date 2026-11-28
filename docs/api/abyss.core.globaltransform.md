# GlobalTransform

Struct in `Abyss.Core`, from `Abyss.Core`.

Where an entity is in world space, as an affine matrix, which is not the shape of [`Transform`](abyss.core.transform.md).

```csharp
public struct GlobalTransform
```

## Remarks

Bevy stores it as `Affine3A`: three basis vectors and a translation, 64 bytes aligned to 16, cheaper to compose and the renderer's shape. **A world-space rotation is not a field:** it is taken apart from the axes, by [`WorldSpace.Rotation`](abyss.core.worldspace.md#rotation) and [`WorldSpace.Scale`](abyss.core.worldspace.md#scale). The world position is a field.

Written by Bevy's propagation in `PostUpdate`: read it, do not write it. Each lane is a `Vec3A`, three floats and padding, so the fourth means nothing.

## Properties

### TranslationX

```csharp
public readonly float TranslationX { get; }
```

World-space position, x.

### TranslationY

```csharp
public readonly float TranslationY { get; }
```

World-space position, y.

### TranslationZ

```csharp
public readonly float TranslationZ { get; }
```

World-space position, z.

## Fields

### AxisX

```csharp
public Vector128<float> AxisX
```

The matrix's x basis vector: rotation and scale, x column. Fourth lane is padding.

### AxisY

```csharp
public Vector128<float> AxisY
```

The matrix's y basis vector. Fourth lane is padding.

### AxisZ

```csharp
public Vector128<float> AxisZ
```

The matrix's z basis vector. Fourth lane is padding.

### Translation

```csharp
public Vector128<float> Translation
```

World-space position. Fourth lane is padding.
