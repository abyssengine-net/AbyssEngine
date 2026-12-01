# Transform

Struct in `Abyss.Core`, from `Abyss.Core`.

An entity's position, rotation and scale relative to its parent.

```csharp
public struct Transform
```

## Remarks

A mirror of Bevy's `Transform`, which is `#[repr(Rust)]`: `glam::Quat` is a 16-byte SIMD register, so the compiler moves the quaternion to offset 0 and the struct is 48 bytes aligned to 16, not the 40 aligned to 4 the Rust definition suggests. The fields are in storage order, and [`World.Transform`](abyss.core.world.md#transform) checks every offset against the table the engine got from the Rust compiler, so a Bevy, glam or optimization change that moves a field is a startup error naming it, not a silent misread.

The zero value is not the identity: components spawn zeroed, with zero scale and a zero quaternion, so fill a spawn batch with [`Transform.Identity`](abyss.core.transform.md#identity).

[`GlobalTransform`](abyss.core.globaltransform.md) is computed in Bevy's `PostUpdate`, by [`World.RunBevyFrame`](abyss.core.world.md#runbevyframe) or the windowed loop, not by [`Schedule.Run`](abyss.core.schedule.md#run); see [`EngineSystems.ResolveTransforms`](abyss.core.enginesystems.md#resolvetransforms).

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

### Rotation

```csharp
public Quaternion Rotation { readonly get; set; }
```

Rotation as a quaternion: [`Transform.RotationSimd`](abyss.core.transform.md#rotationsimd) seen as one, at no cost.

### Translation

```csharp
public Vector3 Translation { readonly get; set; }
```

Offset from the parent's origin: [`Transform.TranslationX`](abyss.core.transform.md#translationx), [`Transform.TranslationY`](abyss.core.transform.md#translationy) and [`Transform.TranslationZ`](abyss.core.transform.md#translationz) as one.

### Scale

```csharp
public Vector3 Scale { readonly get; set; }
```

Scale along each axis: [`Transform.ScaleX`](abyss.core.transform.md#scalex), [`Transform.ScaleY`](abyss.core.transform.md#scaley) and [`Transform.ScaleZ`](abyss.core.transform.md#scalez) as one.

### Identity

```csharp
public static Transform Identity { get; }
```

No translation, no rotation, unit scale.

## Fields

### RotationSimd

```csharp
public Vector128<float> RotationSimd
```

Rotation as a quaternion, in `x, y, z, w` order, as the SIMD value Bevy stores: what [`Transform.Rotation`](abyss.core.transform.md#rotation) reads and writes as a `Quaternion`.

A SIMD value, as glam's `Quat` is in Rust, which gives the struct Bevy's size of 48 bytes and its 16-byte alignment, where a `Quaternion` field would give 40 aligned to 4.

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
