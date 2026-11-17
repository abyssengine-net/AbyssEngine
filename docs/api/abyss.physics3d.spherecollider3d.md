# SphereCollider3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A ball an entity meets things with, scaled by the largest of the entity's scales.

```csharp
public struct SphereCollider3D
```

## Fields

### Radius

```csharp
public float Radius
```

How far its surface is from its middle.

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
