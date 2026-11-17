# Transform

Struct in `Abyss.Core`, from `Abyss.Core`.

An entity's position, rotation and scale relative to its parent.

```csharp
public struct Transform
```

## Remarks

A mirror of **Bevy's** `Transform`, which is `#[repr(Rust)]`: `glam::Quat` is a 16-byte SIMD register, so the compiler hoists the quaternion to offset 0 and the struct is 48 bytes aligned to 16, not the 40 aligned to 4 the Rust definition suggests.

The fields are in *storage* order, and [`World.Transform`](abyss.core.world.md#transform) checks every offset against the table the engine recovered from the Rust compiler, so a Bevy, glam or optimization change that moved a field is a startup error naming it, not a silent misread.

**The zero value is not the identity:** components spawn zeroed, with zero scale and a zero quaternion. Fill a spawn batch with [`Transform.Identity`](abyss.core.transform.md#identity).

**Propagation is not in your schedule.** [`GlobalTransform`](abyss.core.globaltransform.md) is computed in Bevy's `PostUpdate`, by [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe) or the windowed loop, not [`Schedule.Run`](abyss.core.schedule.md#run); see [`EngineSystems.ResolveTransforms`](abyss.core.enginesystems.md#resolvetransforms).

## Properties

### RotationX

```csharp
public float RotationX { readonly get; set; }
```

Rotation quaternion, x component.

### RotationY

```csharp
public float RotationY { readonly get; set; }
```

Rotation quaternion, y component.

### RotationZ

```csharp
public float RotationZ { readonly get; set; }
```

Rotation quaternion, z component.

### RotationW

```csharp
public float RotationW { readonly get; set; }
```

Rotation quaternion, w component.

### Identity

```csharp
public static Transform Identity { get; }
```

No translation, no rotation, unit scale.

## Fields

### Rotation

```csharp
public Vector128<float> Rotation
```

Rotation as a quaternion, in `x, y, z, w` order.

A SIMD lane, as in Rust, which gives the struct Bevy's 16-byte alignment. Build one with `Vector128.Create(x, y, z, w)`; read the parts with [`Transform.RotationX`](abyss.core.transform.md#rotationx) and its neighbors.

### TranslationX

```csharp
public float TranslationX
```

Offset from the parent's origin.

### TranslationY

```csharp
public float TranslationY
```

Offset from the parent's origin.

### TranslationZ

```csharp
public float TranslationZ
```

Offset from the parent's origin.

### ScaleX

```csharp
public float ScaleX
```

Scale along the x axis.

### ScaleY

```csharp
public float ScaleY
```

Scale along the y axis.

### ScaleZ

```csharp
public float ScaleZ
```

Scale along the z axis.
