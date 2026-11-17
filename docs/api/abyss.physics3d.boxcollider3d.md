# BoxCollider3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A box an entity meets things with: on its [`Rigidbody3D`](abyss.physics3d.rigidbody3d.md), or the nearest one above it, or ground where there is none. The other colliders are on a body the same way. Its size and place in the entity's own units, scaled with it.

```csharp
public struct BoxCollider3D
```

## Fields

### Size

```csharp
public Vector3 Size
```

How wide, high and deep it is.

### Offset

```csharp
public Vector3 Offset
```

Where its middle is, from the entity's.

### IsTrigger

```csharp
public bool IsTrigger
```

Whether it meets nothing.

### Material

```csharp
public AssetRef<PhysicsMaterial3D> Material
```

What it is made of; none for Physics 3D's settings' default.

### Density

```csharp
public float Density
```

How heavy it is for its size, in kilograms a cubic meter: what its body's mass is worked out from where its Rigidbody 3D says Use Auto Mass.
