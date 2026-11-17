# DistanceJoint3D

Struct in `Abyss.Physics3D`, from `Abyss.Physics3D`.

Two bodies kept [`DistanceJoint3D.Distance`](abyss.physics3d.distancejoint3d.md#distance) apart, as a rod between them, or with [`DistanceJoint3D.MaxDistanceOnly`](abyss.physics3d.distancejoint3d.md#maxdistanceonly) no further, as a rope: the body this is on and [`DistanceJoint3D.ConnectedBody`](abyss.physics3d.distancejoint3d.md#connectedbody), or a point in the world where that is none.

```csharp
public struct DistanceJoint3D
```

## Remarks

With [`DistanceJoint3D.AutoConfigureDistance`](abyss.physics3d.distancejoint3d.md#autoconfiguredistance) the distance is how far apart the anchors are as the joint is made, and it says what that was. Anchors and breaking as [`FixedJoint3D`](abyss.physics3d.fixedjoint3d.md)'s.

## Fields

### ConnectedBody

```csharp
public EntityRef ConnectedBody
```

The other body: an entity with a Rigidbody 3D, or under one; none for a point in the world.

### EnableCollision

```csharp
public bool EnableCollision
```

Whether the two bodies still meet each other.

### AutoConfigureConnectedAnchor

```csharp
public bool AutoConfigureConnectedAnchor
```

Whether the connected anchor is made where the anchor is as the joint is made.

### Anchor

```csharp
public Vector3 Anchor
```

Where it holds this body, in its entity's own units.

### ConnectedAnchor

```csharp
public Vector3 ConnectedAnchor
```

Where it holds the other, in its entity's own units, or in the world's where there is none.

### AutoConfigureDistance

```csharp
public bool AutoConfigureDistance
```

Whether the distance is how far apart the anchors are as the joint is made.

### Distance

```csharp
public float Distance
```

How far apart the anchors are kept, in meters.

### MaxDistanceOnly

```csharp
public bool MaxDistanceOnly
```

Whether the bodies may come nearer than [`DistanceJoint3D.Distance`](abyss.physics3d.distancejoint3d.md#distance), as on a rope, and only go no further.

### BreakForce

```csharp
public float BreakForce
```

The force it breaks at, in newtons; infinity never.

### BreakTorque

```csharp
public float BreakTorque
```

The torque it breaks at, in newton meters; infinity never.
