# CylinderCollider3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

A cylinder an entity meets things with: flat at each end, so it stands on an end and rolls on its side, as a barrel, a wheel or a pillar does; and a character's that stands on a ledge's edge while any of it is over it, where a capsule's round foot rolls off it or up it. Its radius is scaled by the larger of the entity's scales across it, its height by the scale along it.

```csharp
public struct CylinderCollider3D
```

## Fields

### Radius

```csharp
public float Radius
```

How far its side is from the line down its middle.

### Height

```csharp
public float Height
```

How long it is from one flat end to the other.

### Direction

```csharp
public CylinderDirection3D Direction
```

Which of the entity's own axes it lies along.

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
